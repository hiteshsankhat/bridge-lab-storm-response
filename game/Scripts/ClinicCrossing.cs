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
		var header = GetNode<Label>("Header/Bar/Context");
		var boardSection = content.GetNode<VBoxContainer>("Board");
		var missionMap = boardSection.GetNode<MissionMapView>("Routes/MapPanel/MissionMap");
		var route = boardSection.GetNode<VBoxContainer>("Routes/RouteCard/Body");
		var routeTitle = route.GetNode<Label>("RouteHeading/RouteTitle");
		var routeStatus = route.GetNode<PanelContainer>("RouteStatus");
		var routeStatusText = routeStatus.GetNode<Label>("Status");
		var details = route.GetNode<Label>("RouteDetails");
		var routeNote = route.GetNode<Label>("RouteNote");
		var footbridge = route.GetNode<Button>("RouteButtons/FootbridgeButton");
		var cart = route.GetNode<Button>("RouteButtons/CartButton");
		var startRepair = route.GetNode<Button>("StartRepairButton");
		var deliverButton = route.GetNode<Button>("DeliverButton");
		var panel = content.GetNode<PanelContainer>("ChallengePanel");
		var questionBody = panel.GetNode<VBoxContainer>("Body");
		var questionTitle = questionBody.GetNode<Label>("Job");
		var question = questionBody.GetNode<Label>("Question");
		var feedbackCard = questionBody.GetNode<PanelContainer>("Feedback");
		var feedback = feedbackCard.GetNode<Label>("Message");
		var hintButton = questionBody.GetNode<Button>("Controls/HintButton");
		var hintPanel = questionBody.GetNode<PanelContainer>("AnswerLayout/HintPanel");
		var hintBody = hintPanel.GetNode<VBoxContainer>("Body");
		var fractionGroups = hintBody.GetNode<HFlowContainer>("FractionGroups");
		var numberLine = hintBody.GetNode<Label>("NumberLine");
		var measurementHint = hintBody.GetNode<VBoxContainer>("MeasurementHint");
		var measurementStrip = measurementHint.GetNode<HBoxContainer>("MeasurementStrip");
		var measurementCaption = measurementHint.GetNode<Label>("MeasurementCaption");
		var ratioTable = hintBody.GetNode<GridContainer>("RatioTable");
		var hintText = hintBody.GetNode<Label>("HintText");
		var choices = questionBody.GetNode<VBoxContainer>("AnswerLayout/Choices");
		var exactAnswer = choices.GetNode<HFlowContainer>("ExactAnswer");
		var numeratorInput = exactAnswer.GetNode<LineEdit>("Fields/Numerator");
		var denominatorInput = exactAnswer.GetNode<LineEdit>("Fields/Denominator");
		var answerUnit = exactAnswer.GetNode<Label>("Fields/Unit");
		var submitExact = exactAnswer.GetNode<Button>("SubmitExact");
		var practiceOffer = questionBody.GetNode<PanelContainer>("PracticeOffer");
		var practiceButton = practiceOffer.GetNode<Button>("Body/PracticeActions/PracticeButton");
		var keepTryingButton = practiceOffer.GetNode<Button>("Body/PracticeActions/KeepTryingButton");
		var back = questionBody.GetNode<Button>("Controls/BackButton");
		var confirmRepair = questionBody.GetNode<Button>("Controls/ConfirmRepairButton");
		var stock = boardSection.GetNode<HFlowContainer>("StockStrip");
		var timberLabel = stock.GetNode<Label>("TimberCard/Values/Timber");
		var depotLabel = stock.GetNode<Label>("DepotCard/Values/Depot");
		var clinicLabel = stock.GetNode<Label>("ClinicCard/Values/Clinic");
		var footer = content.GetNode<HFlowContainer>("Footer");
		var restartButton = footer.GetNode<Button>("RestartButton");
		var statusCard = content.GetNode<PanelContainer>("ActionStatus");
		var actionStatus = statusCard.GetNode<Label>("Message");
		var debrief = content.GetNode<HFlowContainer>("DebriefPanel");
		var debriefMap = debrief.GetNode<MissionMapView>("MissionMap");
		var results = debrief.GetNode<VBoxContainer>("Results/Body");
		var debriefSummary = results.GetNode<Label>("DebriefSummary");
		var facts = results.GetNode<VBoxContainer>("Facts");
		var debriefCrates = facts.GetNode<Label>("Crates/Value");
		var debriefCrossingRow = facts.GetNode<HBoxContainer>("Crossing");
		var debriefCrossing = debriefCrossingRow.GetNode<Label>("Value");
		var debriefTrips = facts.GetNode<Label>("Trips/Value");
		var debriefTimber = facts.GetNode<Label>("Timber/Value");
		var debriefJobs = results.GetNode<RichTextLabel>("DebriefJobs");
		var replayButton = results.GetNode<Button>("Controls/ReplayButton");
		var debriefBack = results.GetNode<Button>("Controls/MissionSelection");
		void ReturnToBriefing() => GodotMissionPacks.ReturnFromMission(GetTree(), Launch);
		var boardBack = footer.GetNode<Button>("MissionSelection");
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
			choices.GetNode<Button>("AnswerOne"),
			choices.GetNode<Button>("AnswerTwo"),
			choices.GetNode<Button>("AnswerThree")
		};

		var saved = ResumeAttempt;
		ClinicBoardDefinition board;
		try
		{
			board = BoardDefinition ?? GodotMissionPacks.Load(saved);
		}
		catch (Exception error) when (error is IOException or InvalidDataException)
		{
			boardSection.Hide();
			footer.Hide();
			debriefMap.Hide();
			facts.Hide();
			debrief.Show();
			results.GetNode<Label>("DebriefTitle").Text = "Clinic Crossing unavailable";
			debriefSummary.Text = error.Message;
			debriefSummary.Show();
			debriefJobs.Hide();
			replayButton.Text = Launch?.ReturnLabel ?? "Back to briefing";
			replayButton.Pressed += ReturnToBriefing;
			debriefBack.Hide();
			replayButton.GrabFocus();
			return;
		}

		header.Text = board.Title;
		boardSection.GetNode<Label>("Goal").Text = board.Briefing;
		footbridge.Text = board.GetRoute(CrossingId.Footbridge).Name;
		cart.Text = board.GetRoute(CrossingId.CartCrossing).Name;
		missionMap.SetBoard(board);
		debriefMap.SetBoard(board);

		var saveStore = new ClinicSaveStore(Launch?.DatabasePath ?? ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
		var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
		var checkpoint = ClinicCommandRunner.CreateCheckpoint(board, attemptId, saved);
		checkpoint = Launch?.BindAssignment(checkpoint) ?? checkpoint;
		if (Launch?.AssignmentId is not null)
			ClassroomSync.ShowAttemptStatus(results, saveStore, attemptId);
		var mission = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
		var activeJob = checkpoint.Snapshot.ActiveChallenge;
		var initialized = false;

		var selectedCrossing = mission.IsOpen(CrossingId.CartCrossing)
			? CrossingId.CartCrossing
			: CrossingId.Footbridge;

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
			statusCard.Visible = message.Length > 0;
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
			var repairs = board.Routes.Where(item => !item.InitiallyOpen && mission.IsOpen(item.Id))
				.Select(item => item.Name).ToArray();
			debriefCrates.Text = $"{mission.ClinicCrates}/{mission.RequiredCrates} crates delivered";
			debriefCrossingRow.Visible = repairs.Length > 0;
			debriefCrossing.Text = $"{string.Join(", ", repairs)} repaired";
			string trip = mission.DeliveryTrips == 1 ? "trip" : "trips";
			debriefTrips.Text = $"{mission.DeliveryTrips} delivery {trip}";
			debriefTimber.Text = $"{TimberLengthText.Format(mission.Timber)} timber left";
			debriefJobs.Text = FormatDebriefJobs();
			debriefMap.SetClinicProgress(mission.IsOpen(CrossingId.Footbridge), mission.IsOpen(CrossingId.CartCrossing),
				mission.DepotCrates, mission.ClinicCrates);
			boardSection.Hide();
			panel.Hide();
			footer.Hide();
			debrief.Show();
			boardScroll.ScrollVertical = 0;
			FocusWhenReady(replayButton);
		}

		int GetDeliveryAmount()
		{
			return activeJob is not null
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
			var cargo = crossing.Capacity == 1 ? "crate" : "crates";
			routeTitle.Text = crossing.Name;
			routeStatus.ThemeTypeVariation = isOpen ? "StatusOpen" : "StatusBlocked";
			routeStatusText.ThemeTypeVariation = isOpen ? "OpenText" : "BlockedText";
			routeStatusText.Text = isOpen ? "✓  Open" : "×  Blocked";
			details.Text = $"Repair cost  {TimberLengthText.Format(crossing.RepairCost)}\nCapacity  {crossing.Capacity} {cargo}/trip";
			footbridge.SetPressedNoSignal(id == CrossingId.Footbridge);
			cart.SetPressedNoSignal(id == CrossingId.CartCrossing);
			missionMap.SetClinicProgress(mission.IsOpen(CrossingId.Footbridge), mission.IsOpen(CrossingId.CartCrossing),
				mission.DepotCrates, mission.ClinicCrates, crossing.ContentId);

			var repairRejection = mission.GetRepairRejection(id);
			routeNote.Text = (isOpen ? mission.GetDeliveryRejection(id, 1) : repairRejection) ?? "";
			routeNote.Visible = routeNote.Text.Length > 0;
			startRepair.Visible = !isOpen;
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

		void ShowFeedback(string message, bool solved = false)
		{
			feedbackCard.ThemeTypeVariation = solved ? "StatusOpen" : "FeedbackCard";
			feedback.ThemeTypeVariation = solved ? "OpenText" : "FeedbackText";
			feedback.Text = message;
			feedbackCard.Visible = message.Length > 0;
		}

		void RefreshQuestionResult(ClinicChallengeSnapshot job)
		{
			var challenge = mission.GetChallenge(job);
			var canAnswer = !job.IsSolved && job.PendingPracticeId is null;
			ShowFeedback(mission.GetQuestionFeedback(job), job.IsSolved);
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
			fractionGroups.Hide();
			ClearVisual(fractionGroups);
			measurementHint.Hide();
			ratioTable.Hide();
			ClearVisual(measurementStrip);
			ClearVisual(ratioTable);

			switch (visual?.Type)
			{
				case "number_line":
					var step = visual.Step!.ToTimber().Quarters;
					var jumps = visual.Jumps!;
					if (jumps.Sum() <= 15)
					{
						foreach (int jump in jumps)
						{
							var group = new VBoxContainer();
							group.AddThemeConstantOverride("separation", 5);
							group.AddChild(new Label
							{
								Text = TimberLengthText.Format(new TimberLength(jump * step)),
								ThemeTypeVariation = "MetricLabel",
								HorizontalAlignment = HorizontalAlignment.Center
							});
							var segments = new HBoxContainer();
							segments.AddThemeConstantOverride("separation", 3);
							for (int index = 0; index < jump; index++)
							{
								var segment = new PanelContainer { ThemeTypeVariation = "FractionSegment" };
								segment.AddChild(new Label { Text = TimberLengthText.Format(new TimberLength(step)) });
								segments.AddChild(segment);
							}
							group.AddChild(segments);
							fractionGroups.AddChild(group);
						}
						fractionGroups.Show();
					}
					numberLine.Text = FormatNumberLine(visual.Step, jumps);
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
			questionTitle.Text = job.Phase == ClinicQuestionPhase.Practice
				? "Practice question" : $"{board.GetRoute(job.Crossing).Name} repair";
			question.Text = challenge.Prompt;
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
					answers[i].Text = $"○  {value.Numerator}/{value.Denominator} {value.Unit}";
				}
			}

			RefreshQuestionResult(job);
			boardSection.Hide();
			panel.Show();
			boardScroll.ScrollVertical = 0;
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
				ShowFeedback("Enter a whole number for the numerator.");
				numeratorInput.GrabFocus();
				return;
			}

			if (!int.TryParse(denominatorInput.Text, out var denominator) || denominator == 0)
			{
				ShowFeedback("Enter a nonzero whole number for the denominator.");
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
		missionMap.RoutePicked += routeId =>
		{
			var id = board.Routes.Single(item => item.ContentId == routeId).Id;
			var button = id == CrossingId.Footbridge ? footbridge : cart;
			if (!button.Disabled)
			{
				SelectCrossing(id);
				button.GrabFocus();
			}
		};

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
			boardSection.Show();
			boardScroll.ScrollVertical = 0;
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

		RefreshCrossing();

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
				strip.AddChild(new PanelContainer
				{
					ThemeTypeVariation = highlighted ? "FractionSegment" : "UnmarkedSegment",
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
