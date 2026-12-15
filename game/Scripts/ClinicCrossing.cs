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
		var usedHint = false;
		var back = panel.GetNode<Button>("BackButton");
		var confirmRepair = panel.GetNode<Button>("ConfirmRepairButton");
		var timberLabel = content.GetNode<Label>("StockStrip/Timber");
		var deliverButton = content.GetNode<Button>("DeliverButton");
		var restartButton = content.GetNode<Button>("RestartButton");
		var depotLabel = content.GetNode<Label>("StockStrip/Depot");
		var clinicLabel = content.GetNode<Label>("StockStrip/Clinic");
		var goalLabel = content.GetNode<Label>("Goal");
		var debrief = GetNode<VBoxContainer>("Page/DebriefPanel");
		var debriefSummary = debrief.GetNode<Label>("DebriefSummary");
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

		var selectedQuestion = mission.IsOpen(CrossingId.CartCrossing)
			? cartQuestion
			: footbridgeQuestion;
		missionMap.UpdateCrossingMarkers(
			mission.IsOpen(CrossingId.Footbridge),
			mission.IsOpen(CrossingId.CartCrossing));

		var hadWrongAnswer = false;
		var repairOutcome = saved?.RepairOutcome ?? "";
		deliverButton.Hide();
		var questionSolved = false;
		var submittedChoices = Array.Empty<int>();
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

		bool TrySaveProgress(
			ClinicMissionState nextMission,
			string outcome,
			ClinicChallengeSnapshot? activeChallenge = null)
		{
			try
			{
				var snapshot = nextMission.CreateSnapshot() with
				{
					ActiveChallenge = activeChallenge,
					Metadata = attemptMetadata
				};
				saveStore.Save(new SavedClinicAttempt(attemptId, snapshot, outcome));
			}
			catch (SqliteException error)
			{
				goalLabel.Text = "Could not save progress. Try again.";
				GD.PushError(error.Message);
				return false;
			}

			mission = nextMission;
			goalLabel.Text = "Deliver 2 crates to the clinic";
			return true;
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

			var canRepair = mission.CanRepair(id);
			if (!isOpen && !canRepair)
			{
				details.Text += "\nNot enough timber to repair.";
			}

			startRepair.Disabled = !canRepair;
			var deliveryAmount = GetDeliveryAmount();
			deliverButton.Visible = deliveryAmount > 0;
			deliverButton.Text = deliveryAmount == 1
				? "Deliver 1 crate"
				: $"Deliver {deliveryAmount} crates";
		}

		void SelectCrossing(RepairQuestion repairQuestion)
		{
			selectedQuestion = repairQuestion;
			RefreshCrossing();
		}

		void ShowChallenge(ClinicChallengeSnapshot challenge)
		{
			var isFootbridge = challenge.Crossing == CrossingId.Footbridge;
			selectedQuestion = isFootbridge ? footbridgeQuestion : cartQuestion;
			submittedChoices = challenge.SubmittedChoices;
			usedHint = challenge.UsedHint;
			questionSolved = challenge.IsSolved;
			hadWrongAnswer = Array.Exists(
				submittedChoices, choice => choice != selectedQuestion.CorrectChoice);

			question.Text = selectedQuestion.Prompt;
			feedback.Text = hadWrongAnswer ? selectedQuestion.RetryFeedback : "";
			if (questionSolved)
			{
				feedback.Text = selectedQuestion.SuccessFeedback;
			}

			hintButton.Visible = isFootbridge && !questionSolved;
			hintPanel.Visible = isFootbridge && usedHint;
			confirmRepair.Visible = questionSolved;

			for (int i = 0; i < answers.Length; i++)
			{
				answers[i].Text = selectedQuestion.Choices[i];
				answers[i].Disabled = questionSolved;
			}

			panel.Show();
			RefreshCrossing();
			footbridge.Disabled = true;
			cart.Disabled = true;
			startRepair.Disabled = true;

			var focusTarget = questionSolved ? confirmRepair : answers[0];
			Callable.From(() => focusTarget.GrabFocus()).CallDeferred();
		}

		void CheckAnswer(int choice)
		{
			bool isCorrect = choice == selectedQuestion.CorrectChoice;
			int[] nextChoices = [.. submittedChoices, choice];
			var challenge = new ClinicChallengeSnapshot(
				selectedQuestion.Crossing, nextChoices, usedHint, IsSolved: isCorrect);
			if (!TrySaveProgress(mission, repairOutcome, challenge))
			{
				return;
			}

			submittedChoices = nextChoices;
			if (!isCorrect)
			{
				feedback.Text = selectedQuestion.RetryFeedback;
				hadWrongAnswer = true;
				return;
			}

			feedback.Text = selectedQuestion.SuccessFeedback;
			hintButton.Hide();
			foreach (var answer in answers)
			{
				answer.Disabled = true;
			}

			questionSolved = true;
			confirmRepair.Show();
			confirmRepair.GrabFocus();
		}

		footbridge.Pressed += () => SelectCrossing(footbridgeQuestion);
		cart.Pressed += () => SelectCrossing(cartQuestion);

		startRepair.Pressed += () =>
		{
			var challenge = new ClinicChallengeSnapshot(
				selectedQuestion.Crossing, [], UsedHint: false, IsSolved: false);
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
			questionSolved = false;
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
			var challenge = new ClinicChallengeSnapshot(
				selectedQuestion.Crossing, submittedChoices,
				UsedHint: true, IsSolved: questionSolved);
			if (!TrySaveProgress(mission, repairOutcome, challenge))
			{
				return;
			}

			usedHint = true;
			hintPanel.Show();
		};

		back.Pressed += () =>
		{
			if (TrySaveProgress(mission, repairOutcome))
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
			if (!questionSolved)
			{
				return;
			}

			var nextMission = ClinicMissionState.FromSnapshot(mission.CreateSnapshot());
			var outcome = hadWrongAnswer || usedHint ? "Supported" : "Independent";
			if (!nextMission.TryRepair(selectedQuestion.Crossing) ||
				!TrySaveProgress(nextMission, outcome))
			{
				return;
			}

			repairOutcome = outcome;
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
				return;
			}

			var nextMission = ClinicMissionState.FromSnapshot(mission.CreateSnapshot());
			if (!nextMission.TryDeliver(selectedQuestion.Crossing) ||
				!TrySaveProgress(nextMission, repairOutcome))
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
					$"Timber left  {FormatTimber(mission.Timber)}\n" +
					$"Repair question  {repairOutcome}";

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
		if (saved?.Snapshot.ActiveChallenge is { } activeChallenge)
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
