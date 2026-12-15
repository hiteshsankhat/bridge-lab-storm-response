#nullable enable
using Godot;
using Microsoft.Data.Sqlite;
using System;

public partial class ClinicCrossing : Control
{
	public SavedClinicAttempt? ResumeAttempt { get; set; }

	private sealed record RepairQuestion(
		CrossingId Crossing,
		string Prompt,
		string[] Choices,
		int CorrectChoice,
		string RetryFeedback,
		string SuccessFeedback);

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

		var footbridgeQuestion = new RepairQuestion(
			CrossingId.Footbridge,
			"Two planks each measure ¾ m. How long are they together?",
			new[] { "6/4 m", "6/8 m", "3/4 m" },
			0,
			"Each plank has three quarters. Count the quarters in both planks and try again.",
			"Correct. Six quarters equal 1½ m.");

		var cartQuestion = new RepairQuestion(
			CrossingId.CartCrossing,
			"Which fraction is equivalent to 2 m?",
			new[] { "6/4 m", "8/4 m", "2/4 m" },
			1,
			"One metre contains four quarters. How many quarters are in two metres?",
			"Correct. Eight quarters equal 2 m.");

		var saveStore = new ClinicSaveStore(
			ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
		var saved = ResumeAttempt;
		var mission = saved is null
			? new ClinicMissionState()
			: ClinicMissionState.FromSnapshot(saved.Snapshot);
		var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
		var attemptMetadata = saved?.Snapshot.Metadata
			?? ClinicAttemptMetadata.ForVersionOne(attemptId);
		var activeJob = saved?.Snapshot.ActiveChallenge;
		if (activeJob is not null && string.IsNullOrEmpty(activeJob.JobRunId))
		{
			activeJob = activeJob with { JobRunId = $"{attemptId}-legacy-repair" };
		}

		var closedJobs = saved?.Snapshot.ClosedJobs ?? Array.Empty<ClosedClinicJob>();

		var selectedQuestion = mission.IsOpen(CrossingId.CartCrossing)
			? cartQuestion
			: footbridgeQuestion;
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
			timberLabel.Text = $"Timber {FormatTimber(mission.Timber)}";
			var depotUnit = mission.DepotCrates == 1 ? "crate" : "crates";
			depotLabel.Text = $"Depot {mission.DepotCrates} {depotUnit}";
			clinicLabel.Text = $"Clinic {mission.ClinicCrates} / {ClinicMissionState.RequiredCrates}";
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
				var crossing = ClinicMissionState.GetCrossing(entry.Job.Crossing).Name;
				var result = entry.RepairCommitted ? "Repair committed" : "Repair cancelled";
				return $"{crossing} · {entry.Job.Outcome} · {result}";
			});

			return "Repair questions\n" + string.Join("\n", rows);
		}

		int GetDeliveryAmount()
		{
			return panel.Visible
				? 0
				: mission.GetDeliveryAmount(selectedQuestion.Crossing);
		}

		void RefreshCrossing()
		{
			var id = selectedQuestion.Crossing;
			var crossing = ClinicMissionState.GetCrossing(id);
			var isOpen = mission.IsOpen(id);
			var status = isOpen ? "Open" : "Blocked";
			var cargo = crossing.Capacity == 1 ? "crate" : "crates";

			details.Text = $"{crossing.Name} · {status}\n" +
						$"Repair cost  {FormatTimber(crossing.RepairCost)}\n" +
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

		void SelectCrossing(RepairQuestion repairQuestion)
		{
			selectedQuestion = repairQuestion;
			ShowActionStatus("");
			RefreshCrossing();
		}

		void RefreshQuestionResult(ClinicChallengeSnapshot job)
		{
			var isFootbridge = job.Crossing == CrossingId.Footbridge;
			feedback.Text = "";

			if (job.IsSolved)
			{
				feedback.Text = selectedQuestion.SuccessFeedback;
			}
			else if (job.SubmittedChoices.Length > 0)
			{
				var addedDenominators = isFootbridge && job.SubmittedChoices[^1] == 1;
				feedback.Text = addedDenominators
					? "Both planks are measured in quarters. Add 3 + 3 and keep the denominator 4."
					: selectedQuestion.RetryFeedback;
			}

			hintButton.Visible = isFootbridge && !job.IsSolved;
			hintPanel.Visible = isFootbridge && job.UsedHint;
			confirmRepair.Visible = job.IsSolved;

			foreach (var answer in answers)
			{
				answer.Disabled = job.IsSolved;
			}
		}

		void ShowChallenge(ClinicChallengeSnapshot job)
		{
			selectedQuestion = job.Crossing == CrossingId.Footbridge
				? footbridgeQuestion
				: cartQuestion;
			question.Text = selectedQuestion.Prompt;
			for (int i = 0; i < answers.Length; i++)
			{
				answers[i].Text = selectedQuestion.Choices[i];
			}

			RefreshQuestionResult(job);
			panel.Show();
			RefreshCrossing();
			footbridge.Disabled = true;
			cart.Disabled = true;
			startRepair.Disabled = true;

			var focusTarget = job.IsSolved ? confirmRepair : answers[0];
			Callable.From(() => focusTarget.GrabFocus()).CallDeferred();
		}

		void CheckAnswer(int choice)
		{
			if (activeJob is not { IsSolved: false } job ||
				job.Crossing != selectedQuestion.Crossing ||
				choice < 0 || choice >= selectedQuestion.Choices.Length)
			{
				return;
			}

			var nextJob = job with
			{
				SubmittedChoices = [.. job.SubmittedChoices, choice],
				IsSolved = choice == selectedQuestion.CorrectChoice
			};

			if (!TrySaveProgress(mission, repairOutcome, nextJob))
			{
				return;
			}

			RefreshQuestionResult(nextJob);
			if (nextJob.IsSolved)
			{
				confirmRepair.GrabFocus();
			}
		}

		footbridge.Pressed += () => SelectCrossing(footbridgeQuestion);
		cart.Pressed += () => SelectCrossing(cartQuestion);

		startRepair.Pressed += () =>
		{
			var challenge = mission.TryStartRepairJob(
				selectedQuestion.Crossing, activeJob, Guid.NewGuid().ToString("N"),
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
			if (activeJob is not
				{ Crossing: CrossingId.Footbridge, IsSolved: false, UsedHint: false } job)
			{
				return;
			}

			var nextJob = job with { UsedHint = true };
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
				job.Crossing != selectedQuestion.Crossing)
			{
				ShowActionStatus("Solve this crossing's question before confirming the repair.");
				return;
			}

			var nextMission = ClinicMissionState.FromSnapshot(mission.CreateSnapshot());
			if (!nextMission.TryRepair(job.Crossing))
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

			var crossing = selectedQuestion.Crossing;
			var crates = mission.GetDeliveryAmount(crossing);
			var nextMission = ClinicMissionState.FromSnapshot(mission.CreateSnapshot());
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
				debriefSummary.Text =
					$"Crates delivered  {mission.ClinicCrates} / {ClinicMissionState.RequiredCrates}\n" +
					$"Crossing repaired  {ClinicMissionState.GetCrossing(selectedQuestion.Crossing).Name}\n" +
					$"Delivery trips  {mission.DeliveryTrips}\n" +
					$"Timber left  {FormatTimber(mission.Timber)}";
				debriefJobs.Text = FormatDebriefJobs();

				boardScroll.Hide();
				debrief.Show();
				replayButton.GrabFocus();
				return;
			}

			RefreshCrossing();
		};

		replayButton.Pressed += () => GetTree().ReloadCurrentScene();

		restartButton.Pressed += () => GetTree().ReloadCurrentScene();

		if (saved is null)
		{
			TrySaveProgress(mission, repairOutcome);
		}

		RefreshStock();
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
		Callable.From(() => initialFocus.GrabFocus()).CallDeferred();
	}

	private static string FormatTimber(TimberLength length)
	{
		return length.Quarters switch
		{
			2 => $"½ {length.Unit}",
			6 => $"1½ {length.Unit}",
			_ => $"{(decimal)length.Numerator / length.Denominator:0.##} {length.Unit}"
		};
	}
}
