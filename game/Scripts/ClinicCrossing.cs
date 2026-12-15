#nullable enable
using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;

public partial class ClinicCrossing : Control
{
	public SavedClinicAttempt? ResumeAttempt { get; set; }
	public MissionLaunch? Launch { get; set; }

	public ClinicBoardDefinition? BoardDefinition { get; set; }

	public override void _Ready()
	{
		var boardScroll = GetNode<ScrollContainer>("Page/BoardScroll");
		var content = boardScroll.GetNode<VBoxContainer>("Content");
		var missionMap = content.GetNode<ClinicMap>(
			"Routes/MapPanel/MapView/MapViewport/MissionMap");
		var details = content.GetNode<Label>("Routes/RouteDetails");
		var footbridge = content.GetNode<Button>("Routes/RouteButtons/FootbridgeButton");
		var cart = content.GetNode<Button>("Routes/RouteButtons/CartButton");
		var startRepair = content.GetNode<Button>("StartRepairButton");
		var panel = content.GetNode<VBoxContainer>("ChallengePanel");
		var question = panel.GetNode<Label>("Question");
		var feedback = panel.GetNode<Label>("Feedback");
		var hintButton = panel.GetNode<Button>("HintButton");
		var hintPanel = panel.GetNode<VBoxContainer>("HintPanel");
		var numberLine = hintPanel.GetNode<Label>("NumberLine");
		var measurementHint = hintPanel.GetNode<VBoxContainer>("MeasurementHint");
		var measurementStrip = measurementHint.GetNode<HBoxContainer>("MeasurementStrip");
		var measurementCaption = measurementHint.GetNode<Label>("MeasurementCaption");
		var ratioTable = hintPanel.GetNode<GridContainer>("RatioTable");
		var hintText = hintPanel.GetNode<Label>("HintText");
		var exactAnswer = panel.GetNode<HBoxContainer>("ExactAnswer");
		var numeratorInput = exactAnswer.GetNode<LineEdit>("Numerator");
		var denominatorInput = exactAnswer.GetNode<LineEdit>("Denominator");
		var answerUnit = exactAnswer.GetNode<Label>("Unit");
		var submitExact = exactAnswer.GetNode<Button>("SubmitExact");
		var practiceOffer = panel.GetNode<VBoxContainer>("PracticeOffer");
		var practiceButton = practiceOffer.GetNode<Button>("PracticeActions/PracticeButton");
		var keepTryingButton = practiceOffer.GetNode<Button>("PracticeActions/KeepTryingButton");
		var back = panel.GetNode<Button>("BackButton");
		var confirmRepair = panel.GetNode<Button>("ConfirmRepairButton");
		var timberLabel = content.GetNode<Label>("StockStrip/Timber");
		var deliverButton = content.GetNode<Button>("DeliverButton");
		var restartButton = content.GetNode<Button>("RestartButton");
		var depotLabel = content.GetNode<Label>("StockStrip/Depot");
		var clinicLabel = content.GetNode<Label>("StockStrip/Clinic");
		var actionStatus = content.GetNode<Label>("ActionStatus");
		var debrief = GetNode<VBoxContainer>("Page/DebriefPanel");
		var debriefSummary = debrief.GetNode<Label>("DebriefSummary");
		var debriefJobs = debrief.GetNode<RichTextLabel>("DebriefJobs");
		var replayButton = debrief.GetNode<Button>("ReplayButton");
		var debriefBack = debrief.GetNode<Button>("MissionSelection");
		void ReturnToBriefing() => GodotMissionPacks.ReturnFromMission(GetTree(), Launch);
		var boardBack = content.GetNode<Button>("MissionSelection");
		boardBack.Pressed += ReturnToBriefing;
		debriefBack.Pressed += ReturnToBriefing;
		if (Launch is not null)
		{
			boardBack.Text = Launch.ReturnLabel;
			debriefBack.Text = Launch.ReturnLabel;
		}
		debrief.Hide();
		var answers = new[]
		{
			panel.GetNode<Button>("AnswerOne"),
			panel.GetNode<Button>("AnswerTwo"),
			panel.GetNode<Button>("AnswerThree")
		};

		var saved = ResumeAttempt;
		ClinicBoardDefinition board;
		try
		{
			board = BoardDefinition ?? GodotMissionPacks.Load(saved);
		}
		catch (Exception error) when (error is IOException or InvalidDataException)
		{
			content.Hide();
			debrief.Show();
			debrief.GetNode<Label>("DebriefTitle").Text = "Clinic Crossing unavailable";
			debriefSummary.Text = error.Message;
			debriefJobs.Hide();
			replayButton.Text = Launch?.ReturnLabel ?? "Back to briefing";
			replayButton.Pressed += ReturnToBriefing;
			debriefBack.Hide();
			replayButton.GrabFocus();
			return;
		}

		content.GetNode<Label>("Title").Text = board.Title;
		content.GetNode<Label>("Goal").Text = board.Briefing;
		footbridge.Text = board.GetRoute(CrossingId.Footbridge).Name;
		cart.Text = board.GetRoute(CrossingId.CartCrossing).Name;
		missionMap.Render(board);

		var saveStore = new ClinicSaveStore(Launch?.DatabasePath ?? ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
		var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
		var checkpoint = ClinicCommandRunner.CreateCheckpoint(board, attemptId, saved);
		checkpoint = Launch?.BindAssignment(checkpoint) ?? checkpoint;
		if (Launch?.AssignmentId is not null)
			ClassroomSync.ShowAttemptStatus(debrief, saveStore, attemptId);
		var mission = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
		var activeJob = checkpoint.Snapshot.ActiveChallenge;
		var initialized = false;

		var selectedCrossing = mission.IsOpen(CrossingId.CartCrossing)
			? CrossingId.CartCrossing
			: CrossingId.Footbridge;
		missionMap.UpdateCrossingMarkers(
			mission.IsOpen(CrossingId.Footbridge),
			mission.IsOpen(CrossingId.CartCrossing));

		deliverButton.Hide();
		confirmRepair.Hide();
		panel.Hide();
		footbridge.FocusNeighborBottom = footbridge.GetPathTo(cart);
		cart.FocusNeighborTop = cart.GetPathTo(footbridge);
		startRepair.Disabled = true;

		void RefreshStock()
		{
			timberLabel.Text = $"Timber {TimberLengthText.Format(mission.Timber)}";
			var depotUnit = mission.DepotCrates == 1 ? "crate" : "crates";
			depotLabel.Text = $"Depot {mission.DepotCrates} {depotUnit}";
			clinicLabel.Text = $"Clinic {mission.ClinicCrates} / {mission.RequiredCrates}";
		}

		void ShowActionStatus(string message)
		{
			actionStatus.Text = message;
			actionStatus.Visible = message.Length > 0;
		}

		bool TryInitializeAttempt()
		{
			try
			{
				initialized = saveStore.InitializeAttempt(checkpoint, saved);
				if (!initialized)
				{
					ShowActionStatus("This attempt changed. Reopen it from the briefing.");
				}
				return initialized;
			}
			catch (Exception error) when (error is SqliteException or InvalidDataException or System.Text.Json.JsonException)
			{
				ShowActionStatus("Could not save progress. Try again.");
				GD.PushError(error.Message);
				return false;
			}
		}

		bool TryRunCommand(ClinicCommand command)
		{
			var accepted = ClinicCommandRunner.TryApply(board, checkpoint, command, out var rejection);
			if (accepted is null)
			{
				if (rejection is not null)
				{
					ShowActionStatus(rejection);
				}
				return false;
			}
			if (!initialized && !TryInitializeAttempt())
			{
				return false;
			}

			try
			{
				if (!saveStore.AppendCommand(checkpoint, command, accepted))
				{
					ShowActionStatus("This attempt changed. Reopen it from the briefing.");
					return false;
				}
			}
			catch (Exception error) when (error is SqliteException or InvalidDataException or System.Text.Json.JsonException)
			{
				ShowActionStatus("Could not save progress. Try again.");
				GD.PushError(error.Message);
				return false;
			}

			GameplayAudio.AfterSave(this, checkpoint, accepted, command);
			checkpoint = accepted.Attempt;
			mission = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
			activeJob = checkpoint.Snapshot.ActiveChallenge;
			ShowActionStatus("");
			return true;
		}

		string FormatDebriefJobs()
		{
			var closedJobs = checkpoint.Snapshot.ClosedJobs ?? [];
			if (closedJobs.Length == 0)
			{
				return string.IsNullOrEmpty(checkpoint.RepairOutcome)
					? "No repair question results recorded."
					: $"Repair question · {checkpoint.RepairOutcome}";
			}

			var rows = Array.ConvertAll(closedJobs, entry =>
			{
				var crossing = board.GetRoute(entry.Job.Crossing).Name;
				var result = entry.RepairCommitted ? "Repair committed" : "Repair cancelled";
				return $"{crossing} · {entry.Job.Outcome} · {result}";
			});

			return "Repair questions\n" + string.Join("\n", rows);
		}

		void ShowDebrief()
		{
			var repairs = board.Routes.Where(route => !route.InitiallyOpen && mission.IsOpen(route.Id))
				.Select(route => route.Name).ToArray();
			var repairedNames = repairs.Length == 0 ? "None" : string.Join(", ", repairs);
			var repairLabel = repairs.Length == 1 ? "Crossing repaired" : "Crossings repaired";
			debriefSummary.Text =
				$"Crates delivered  {mission.ClinicCrates} / {mission.RequiredCrates}\n" +
				$"{repairLabel}  {repairedNames}\n" +
				$"Delivery trips  {mission.DeliveryTrips}\n" +
				$"Timber left  {TimberLengthText.Format(mission.Timber)}";
			debriefJobs.Text = FormatDebriefJobs();
			boardScroll.Hide();
			debrief.Show();
			debriefBack.GrabFocus();
		}

		int GetDeliveryAmount()
		{
			return panel.Visible
				? 0
				: mission.GetDeliveryAmount(selectedCrossing);
		}

		bool ShowDeadEnd()
		{
			if (mission.GetDeadEndReason() is not { } reason)
			{
				return false;
			}
			panel.Hide();
			footbridge.Disabled = true;
			cart.Disabled = true;
			startRepair.Disabled = true;
			deliverButton.Hide();
			ShowActionStatus(reason);
			FocusWhenReady(restartButton);
			return true;
		}

		void RefreshCrossing()
		{
			var id = selectedCrossing;
			var crossing = board.GetRoute(id);
			var isOpen = mission.IsOpen(id);
			var status = isOpen ? "Open" : "Blocked";
			var cargo = crossing.Capacity == 1 ? "crate" : "crates";

			details.Text = $"{crossing.Name} · {status}\n" +
						$"Repair cost  {TimberLengthText.Format(crossing.RepairCost)}\n" +
						$"Capacity  {crossing.Capacity} {cargo} per trip";

			var repairRejection = mission.GetRepairRejection(id);
			if (!isOpen && repairRejection is not null)
			{
				details.Text += $"\n{repairRejection}";
			}

			var deliveryRejection = mission.GetDeliveryRejection(id, 1);
			if (deliveryRejection is not null)
			{
				details.Text += $"\n{deliveryRejection}";
			}

			startRepair.Disabled = repairRejection is not null || activeJob is not null;
			var deliveryAmount = GetDeliveryAmount();
			deliverButton.Visible = deliveryAmount > 0;
			deliverButton.Text = deliveryAmount == 1
				? "Deliver 1 crate"
				: $"Deliver {deliveryAmount} crates";
		}

		void SelectCrossing(CrossingId crossing)
		{
			selectedCrossing = crossing;
			ShowActionStatus("");
			RefreshCrossing();
		}

		void RefreshQuestionResult(ClinicChallengeSnapshot job)
		{
			var challenge = mission.GetChallenge(job);
			var canAnswer = !job.IsSolved && job.PendingPracticeId is null;
			feedback.Text = mission.GetQuestionFeedback(job);
			practiceOffer.Visible = job.PendingPracticeId is not null;
			hintButton.Visible = canAnswer && !job.HintIsVisible && !string.IsNullOrWhiteSpace(challenge.Hint);
			hintPanel.Visible = job.HintIsVisible;
			confirmRepair.Visible = job.IsSolved;
			numeratorInput.Editable = canAnswer;
			denominatorInput.Editable = canAnswer;
			submitExact.Disabled = !canAnswer;

			foreach (var answer in answers)
			{
				answer.Disabled = !canAnswer;
			}
		}

		void RenderHint(PackVisualModel? visual)
		{
			numberLine.Hide();
			measurementHint.Hide();
			ratioTable.Hide();
			ClearVisual(measurementStrip);
			ClearVisual(ratioTable);

			switch (visual?.Type)
			{
				case "number_line":
					numberLine.Text = FormatNumberLine(visual.Step!, visual.Jumps!);
					numberLine.Show();
					break;
				case "measurement_strip":
					measurementCaption.Text = RenderMeasurementStrip(measurementStrip, visual);
					measurementHint.Show();
					break;
				case "ratio_table":
					foreach (var label in visual.ColumnLabels!)
					{
						ratioTable.AddChild(new Label { Text = label });
					}
					foreach (var row in visual.Rows!)
					{
						foreach (var cell in row)
						{
							ratioTable.AddChild(new Label { Text = cell });
						}
					}
					ratioTable.Show();
					break;
			}
		}

		void ShowChallenge(ClinicChallengeSnapshot job)
		{
			selectedCrossing = job.Crossing;
			var challenge = mission.GetChallenge(job);
			question.Text = job.Phase == ClinicQuestionPhase.Practice
				? $"Practice question\n{challenge.Prompt}" : challenge.Prompt;
			hintText.Text = challenge.Hint ?? "";
			RenderHint(challenge.VisualModel);
			exactAnswer.Visible = challenge.Answer.Type == PackAnswer.ExactFraction;
			numeratorInput.Clear();
			denominatorInput.Clear();
			answerUnit.Text = challenge.Answer.Expected.Unit;

			for (int i = 0; i < answers.Length; i++)
			{
				answers[i].Visible = !exactAnswer.Visible && i < challenge.Answer.Options.Length;
				if (answers[i].Visible)
				{
					var value = challenge.Answer.Options[i].Value;
					answers[i].Text = $"{value.Numerator}/{value.Denominator} {value.Unit}";
				}
			}

			RefreshQuestionResult(job);
			panel.Show();
			RefreshCrossing();
			footbridge.Disabled = true;
			cart.Disabled = true;
			startRepair.Disabled = true;

			Control focusTarget = exactAnswer.Visible ? numeratorInput : answers[0];
			if (job.IsSolved)
			{
				focusTarget = confirmRepair;
			}
			else if (job.PendingPracticeId is not null)
			{
				focusTarget = practiceButton;
			}
			FocusWhenReady(focusTarget);
		}

		void RunQuestionCommand(ClinicChallengeSnapshot job, ClinicCommand command)
		{
			if (!TryRunCommand(command) || activeJob is not { } nextJob)
			{
				return;
			}

			if (nextJob.Phase != job.Phase || nextJob.ChallengeId != job.ChallengeId ||
				(job.PendingPracticeId is not null && nextJob.PendingPracticeId is null))
			{
				ShowChallenge(nextJob);
				return;
			}

			RefreshQuestionResult(nextJob);
			if (nextJob.IsSolved)
			{
				confirmRepair.GrabFocus();
			}
			else if (nextJob.PendingPracticeId is not null)
			{
				practiceButton.GrabFocus();
			}
		}

		void CheckAnswer(int choice)
		{
			if (activeJob is { } job && job.Crossing == selectedCrossing)
			{
				var options = mission.GetChallenge(job).Answer.Options;
				if (choice < options.Length)
				{
					RunQuestionCommand(job, new(ClinicCommandKind.SubmitChoice, JobRunId: job.JobRunId,
						OptionId: options[choice].Id));
				}
			}
		}

		void CheckExactAnswer()
		{
			if (activeJob is not { IsSolved: false, PendingPracticeId: null } job || job.Crossing != selectedCrossing)
			{
				return;
			}

			if (!int.TryParse(numeratorInput.Text, out var numerator))
			{
				feedback.Text = "Enter a whole number for the numerator.";
				numeratorInput.GrabFocus();
				return;
			}

			if (!int.TryParse(denominatorInput.Text, out var denominator) || denominator == 0)
			{
				feedback.Text = "Enter a nonzero whole number for the denominator.";
				denominatorInput.GrabFocus();
				return;
			}

			RunQuestionCommand(job, new(ClinicCommandKind.SubmitExact, JobRunId: job.JobRunId,
				Numerator: numerator, Denominator: denominator));
		}

		void ChoosePractice(bool accept)
		{
			if (activeJob is { } job)
			{
				RunQuestionCommand(job, new(ClinicCommandKind.DecidePractice, JobRunId: job.JobRunId,
					AcceptPractice: accept));
			}
		}

		footbridge.Pressed += () => SelectCrossing(CrossingId.Footbridge);
		cart.Pressed += () => SelectCrossing(CrossingId.CartCrossing);

		startRepair.Pressed += () =>
		{
			if (TryRunCommand(new(ClinicCommandKind.StartRepair, Crossing: selectedCrossing)) && activeJob is { } job)
			{
				ShowChallenge(job);
			}
		};

		answers[0].Pressed += () => CheckAnswer(0);
		answers[1].Pressed += () => CheckAnswer(1);
		answers[2].Pressed += () => CheckAnswer(2);
		submitExact.Pressed += CheckExactAnswer;
		numeratorInput.TextSubmitted += _ => denominatorInput.GrabFocus();
		denominatorInput.TextSubmitted += _ => CheckExactAnswer();
		practiceButton.Pressed += () => ChoosePractice(true);
		keepTryingButton.Pressed += () => ChoosePractice(false);

		void CloseChallenge()
		{
			confirmRepair.Hide();
			panel.Hide();
			footbridge.Disabled = false;
			cart.Disabled = false;
			RefreshCrossing();

			if (ShowDeadEnd())
			{
				return;
			}
			var focusTarget = startRepair.Disabled ? footbridge : startRepair;

			if (deliverButton.Visible)
			{
				focusTarget = deliverButton;
			}

			focusTarget.GrabFocus();
		}

		hintButton.Pressed += () =>
		{
			if (activeJob is { } job && TryRunCommand(new(ClinicCommandKind.RequestHint, JobRunId: job.JobRunId)))
			{
				RefreshQuestionResult(activeJob!);
			}
		};

		back.Pressed += () =>
		{
			if (activeJob is { } job && TryRunCommand(new(ClinicCommandKind.CancelRepair, JobRunId: job.JobRunId)))
			{
				CloseChallenge();
			}
		};

		back.Shortcut = new Shortcut
		{
			Events = [new InputEventKey { Keycode = Key.Escape }]
		};

		confirmRepair.Pressed += () =>
		{
			if (activeJob is not { IsSolved: true } job ||
				job.Crossing != selectedCrossing)
			{
				ShowActionStatus("Solve this crossing's question before confirming the repair.");
				return;
			}

			if (!TryRunCommand(new(ClinicCommandKind.ConfirmRepair, JobRunId: job.JobRunId)))
			{
				return;
			}

			missionMap.UpdateCrossingMarkers(
				mission.IsOpen(CrossingId.Footbridge),
				mission.IsOpen(CrossingId.CartCrossing));
			RefreshStock();

			CloseChallenge();
		};

		deliverButton.Pressed += () =>
		{
			var crates = mission.GetDeliveryAmount(selectedCrossing);
			if (!TryRunCommand(new(ClinicCommandKind.Deliver, Crossing: selectedCrossing, Crates: crates)))
			{
				return;
			}

			RefreshStock();

			if (mission.IsComplete)
			{
				ShowDebrief();
				return;
			}

			RefreshCrossing();
		};

		void StartFreshAttempt()
		{
			try
			{
				GodotMissionPacks.OpenBoard(GetTree(), board, launch: Launch);
			}
			catch (Exception error) when (error is IOException or InvalidDataException)
			{
				ShowActionStatus(error.Message);
				GD.PushError(error.Message);
			}
		}

		replayButton.Pressed += StartFreshAttempt;
		restartButton.Pressed += StartFreshAttempt;

		TryInitializeAttempt();

		RefreshStock();
		if (mission.IsComplete)
		{
			ShowDebrief();
			return;
		}
		if (ShowDeadEnd())
		{
			return;
		}

		if (activeJob is { } activeChallenge)
		{
			ShowChallenge(activeChallenge);
			return;
		}

		if (saved is not null)
		{
			RefreshCrossing();
		}

		var initialFocus = deliverButton.Visible ? deliverButton : footbridge;
		FocusWhenReady(initialFocus);
	}

	private static void FocusWhenReady(Control control)
	{
		Callable.From(() =>
		{
			if (IsInstanceValid(control) && control.IsVisibleInTree() && control is not BaseButton { Disabled: true })
			{
				control.GrabFocus();
			}
		}).CallDeferred();
	}

	private static void ClearVisual(Container container)
	{
		foreach (var child in container.GetChildren())
		{
			container.RemoveChild(child);
			child.QueueFree();
		}
	}

	private static string RenderMeasurementStrip(HBoxContainer strip, PackVisualModel visual)
	{
		int segments = visual.Segments.GetValueOrDefault();
		int marked = visual.HighlightedSegments.GetValueOrDefault();
		if (segments <= 24)
		{
			for (int index = 0; index < segments; index++)
			{
				AddPart(1, index < marked);
			}
		}
		else
		{
			AddPart(marked, true);
			AddPart(segments - marked, false);
		}

		int step = visual.Step!.ToTimber().Quarters;
		var used = TimberLengthText.Format(new TimberLength(marked * step));
		var remaining = TimberLengthText.Format(new TimberLength((segments - marked) * step));
		return $"{used} marked · {remaining} remaining";

		void AddPart(int size, bool highlighted)
		{
			if (size > 0)
			{
				strip.AddChild(new ColorRect
				{
					Color = highlighted ? Colors.CadetBlue : Colors.DimGray,
					CustomMinimumSize = new Vector2(0, 20),
					SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
					SizeFlagsStretchRatio = size,
					MouseFilter = Control.MouseFilterEnum.Ignore
				});
			}
		}
	}

	private static string FormatNumberLine(PackFraction lengthStep, int[] lengths)
	{
		var step = lengthStep.ToTimber().Quarters;
		var ends = new System.Collections.Generic.List<string> { "0" };
		int position = 0;
		foreach (var jump in lengths)
		{
			position += jump * step;
			ends.Add(TimberLengthText.FormatValue(new TimberLength(position)));
		}

		int tickCount = lengths.Sum();
		var jumps = string.Join(" → ", ends) + " m";
		if (tickCount > 24)
		{
			return jumps;
		}

		var ticks = Enumerable.Range(0, tickCount + 1)
			.Select(tick => TimberLengthText.FormatValue(new TimberLength(tick * step)));
		return string.Join(" ─ ", ticks) + " m\n" + jumps;
	}
}
