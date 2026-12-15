#nullable enable
using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;

public partial class ClinicCrossing : Control
{
	public SavedClinicAttempt? ResumeAttempt { get; set; }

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
		var hintText = hintPanel.GetNode<Label>("HintText");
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
			replayButton.Text = "Back to briefing";
			replayButton.Pressed += () => GetTree().ChangeSceneToFile("res://Scene/briefing.tscn");
			replayButton.GrabFocus();
			return;
		}

		content.GetNode<Label>("Title").Text = board.Title;
		content.GetNode<Label>("Goal").Text = board.Briefing;
		footbridge.Text = board.GetRoute(CrossingId.Footbridge).Name;
		cart.Text = board.GetRoute(CrossingId.CartCrossing).Name;
		missionMap.Render(board);

		var saveStore = new ClinicSaveStore(
			ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
		var mission = saved is null
			? new ClinicMissionState(board)
			: ClinicMissionState.FromSnapshot(board, saved.Snapshot);
		var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
		var attemptMetadata = (saved?.Snapshot.Metadata ?? ClinicAttemptMetadata.Start(attemptId, board)) with
		{
			PackId = board.PackReference.PackId,
			PackVersion = board.PackReference.PackVersion,
			MissionId = board.PackReference.MissionId
		};
		var activeJob = saved?.Snapshot.ActiveChallenge;
		if (activeJob is not null && string.IsNullOrEmpty(activeJob.JobRunId))
		{
			activeJob = activeJob with { JobRunId = $"{attemptId}-legacy-repair" };
		}

		var closedJobs = saved?.Snapshot.ClosedJobs ?? Array.Empty<ClosedClinicJob>();

		var selectedCrossing = mission.IsOpen(CrossingId.CartCrossing)
			? CrossingId.CartCrossing
			: CrossingId.Footbridge;
		missionMap.UpdateCrossingMarkers(
			mission.IsOpen(CrossingId.Footbridge),
			mission.IsOpen(CrossingId.CartCrossing));

		var repairOutcome = saved?.RepairOutcome ?? "";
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

		bool TrySaveProgress(
			ClinicMissionState nextMission,
			string outcome,
			ClinicChallengeSnapshot? activeChallenge = null,
			ClosedClinicJob[]? history = null)
		{
			var nextHistory = history ?? closedJobs;

			try
			{
				var snapshot = nextMission.CreateSnapshot() with
				{
					ActiveChallenge = activeChallenge,
					Metadata = attemptMetadata,
					ClosedJobs = nextHistory
				};
				saveStore.Save(new SavedClinicAttempt(attemptId, snapshot, outcome));
			}
			catch (SqliteException error)
			{
				ShowActionStatus("Could not save progress. Try again.");
				GD.PushError(error.Message);
				return false;
			}

			mission = nextMission;
			repairOutcome = outcome;
			activeJob = activeChallenge;
			closedJobs = nextHistory;
			ShowActionStatus("");
			return true;
		}

		bool TryCloseJob(
			ClinicMissionState nextMission,
			ClinicChallengeSnapshot job,
			bool repairCommitted)
		{
			ClosedClinicJob[] history = [.. closedJobs, new(job, repairCommitted)];
			var outcome = repairCommitted ? job.Outcome : repairOutcome;
			return TrySaveProgress(nextMission, outcome, history: history);
		}

		string FormatDebriefJobs()
		{
			if (closedJobs.Length == 0)
			{
				return string.IsNullOrEmpty(repairOutcome)
					? "No repair question results recorded."
					: $"Repair question · {repairOutcome}";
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
			replayButton.GrabFocus();
		}

		int GetDeliveryAmount()
		{
			return panel.Visible
				? 0
				: mission.GetDeliveryAmount(selectedCrossing);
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
			feedback.Text = "";

			if (job.IsSolved)
			{
				feedback.Text = challenge.SuccessFeedback;
			}
			else if (job.SubmittedChoices.Length > 0)
			{
				feedback.Text = challenge.Answer.Options[job.SubmittedChoices[^1]].Feedback
					?? challenge.RetryFeedback;
			}

			hintButton.Visible = !job.IsSolved && !string.IsNullOrWhiteSpace(challenge.Hint);
			hintPanel.Visible = job.UsedHint;
			confirmRepair.Visible = job.IsSolved;

			foreach (var answer in answers)
			{
				answer.Disabled = job.IsSolved;
			}
		}

		void ShowChallenge(ClinicChallengeSnapshot job)
		{
			selectedCrossing = job.Crossing;
			var challenge = mission.GetChallenge(job);
			question.Text = challenge.Prompt;
			hintText.Text = challenge.Hint ?? "";
			numberLine.Visible = challenge.VisualModel is not null;
			if (challenge.VisualModel is { } visual)
			{
				numberLine.Text = FormatNumberLine(visual);
			}

			for (int i = 0; i < answers.Length; i++)
			{
				answers[i].Visible = i < challenge.Answer.Options.Length;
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

			var focusTarget = job.IsSolved ? confirmRepair : answers[0];
			FocusWhenReady(focusTarget);
		}

		void CheckAnswer(int choice)
		{
			if (activeJob is not { } job || job.Crossing != selectedCrossing ||
				mission.SubmitAnswer(job, choice) is not { } nextJob ||
				!TrySaveProgress(mission, repairOutcome, nextJob))
			{
				return;
			}

			RefreshQuestionResult(nextJob);
			if (nextJob.IsSolved)
			{
				confirmRepair.GrabFocus();
			}
		}

		footbridge.Pressed += () => SelectCrossing(CrossingId.Footbridge);
		cart.Pressed += () => SelectCrossing(CrossingId.CartCrossing);

		startRepair.Pressed += () =>
		{
			var challenge = mission.TryStartRepairJob(
				selectedCrossing, activeJob, Guid.NewGuid().ToString("N"),
				out var rejection);
			if (challenge is null)
			{
				ShowActionStatus(rejection ?? "Could not start the repair.");
				return;
			}

			if (!TrySaveProgress(mission, repairOutcome, challenge))
			{
				return;
			}

			ShowChallenge(challenge);
		};

		answers[0].Pressed += () => CheckAnswer(0);
		answers[1].Pressed += () => CheckAnswer(1);
		answers[2].Pressed += () => CheckAnswer(2);

		void CloseChallenge()
		{
			confirmRepair.Hide();
			panel.Hide();
			footbridge.Disabled = false;
			cart.Disabled = false;
			RefreshCrossing();

			var focusTarget = startRepair.Disabled ? footbridge : startRepair;

			if (deliverButton.Visible)
			{
				focusTarget = deliverButton;
			}

			focusTarget.GrabFocus();
		}

		hintButton.Pressed += () =>
		{
			if (activeJob is not { } job || mission.RequestHint(job) is not { } nextJob)
			{
				return;
			}

			if (TrySaveProgress(mission, repairOutcome, nextJob))
			{
				RefreshQuestionResult(nextJob);
			}
		};

		back.Pressed += () =>
		{
			if (activeJob is { } job && TryCloseJob(mission, job, repairCommitted: false))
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

			var nextMission = ClinicMissionState.FromSnapshot(board, mission.CreateSnapshot());
			if (!nextMission.TryCommitRepair(job))
			{
				ShowActionStatus(nextMission.GetRepairRejection(job.Crossing)
					?? "Could not repair this crossing.");
				return;
			}

			if (!TryCloseJob(nextMission, job, repairCommitted: true))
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
			if (panel.Visible)
			{
				ShowActionStatus("Close the repair question before delivering supplies.");
				return;
			}

			var crossing = selectedCrossing;
			var crates = mission.GetDeliveryAmount(crossing);
			var nextMission = ClinicMissionState.FromSnapshot(board, mission.CreateSnapshot());
			if (!nextMission.TryDeliver(crossing, crates))
			{
				ShowActionStatus(nextMission.GetDeliveryRejection(crossing, crates)
					?? "Could not deliver supplies.");
				return;
			}

			if (!TrySaveProgress(nextMission, repairOutcome))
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
				GodotMissionPacks.OpenBoard(GetTree(), board);
			}
			catch (Exception error) when (error is IOException or InvalidDataException)
			{
				ShowActionStatus(error.Message);
				GD.PushError(error.Message);
			}
		}

		replayButton.Pressed += StartFreshAttempt;
		restartButton.Pressed += StartFreshAttempt;

		if (saved is null)
		{
			TrySaveProgress(mission, repairOutcome);
		}

		RefreshStock();
		if (mission.IsComplete)
		{
			ShowDebrief();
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

	private static void FocusWhenReady(Button button)
	{
		Callable.From(() =>
		{
			if (IsInstanceValid(button) && button.IsVisibleInTree() && !button.Disabled)
			{
				button.GrabFocus();
			}
		}).CallDeferred();
	}

	private static string FormatNumberLine(PackNumberLine visual)
	{
		var step = visual.Step.ToTimber().Quarters;
		var ends = new System.Collections.Generic.List<string> { "0" };
		int position = 0;
		foreach (var jump in visual.Jumps)
		{
			position += jump * step;
			ends.Add(TimberLengthText.FormatValue(new TimberLength(position)));
		}

		int tickCount = visual.Jumps.Sum();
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
