using Godot;
using System;

public partial class ClinicCrossing : Control
{
	private sealed record RepairQuestion(
		string CrossingName,
		int CostInQuarters,
		int Capacity,
		string Prompt,
		string[] Choices,
		int CorrectChoice,
		string RetryFeedback,
		string SuccessFeedback)
	{
		public bool IsOpen { get; set; }
	}

	public override void _Ready()
	{
		var content = GetNode<VBoxContainer>("Page/Content");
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
			"Footbridge",
			6,
			1,
			"Two planks each measure ¾ m. How long are they together?",
			new[] { "6/4 m", "6/8 m", "3/4 m" },
			0,
			"Each plank has three quarters. Count the quarters in both planks and try again.",
			"Correct. Six quarters equal 1½ m.");

		var cartQuestion = new RepairQuestion(
			"Cart crossing",
			8,
			2,
			"Which fraction is equivalent to 2 m?",
			new[] { "6/4 m", "8/4 m", "2/4 m" },
			1,
			"One metre contains four quarters. How many quarters are in two metres?",
			"Correct. Eight quarters equal 2 m.");

		var selectedQuestion = footbridgeQuestion;
		missionMap.UpdateCrossingMarkers(
			footbridgeQuestion.IsOpen, cartQuestion.IsOpen);
		var timberQuarters = 8;
		const int requiredCrates = 2;
		var depotCrates = 2;
		var clinicCrates = 0;
		var deliveryTrips = 0;
		var hadWrongAnswer = false;
		var repairOutcome = "";
		deliverButton.Hide();
		var questionSolved = false;
		confirmRepair.Hide();
		panel.Hide();
		footbridge.FocusNeighborBottom = footbridge.GetPathTo(cart);
		cart.FocusNeighborTop = cart.GetPathTo(footbridge);
		Callable.From(() => footbridge.GrabFocus()).CallDeferred();
		startRepair.Disabled = true;

		int GetDeliveryAmount()
		{
			if (!selectedQuestion.IsOpen || panel.Visible)
			{
				return 0;
			}

			var remaining = requiredCrates - clinicCrates;
			return Math.Min(selectedQuestion.Capacity, Math.Min(depotCrates, remaining));
		}

		void RefreshCrossing()
		{
			var status = selectedQuestion.IsOpen ? "Open" : "Blocked";
			var cargo = selectedQuestion.Capacity == 1 ? "crate" : "crates";
			var cost = FormatTimber(selectedQuestion.CostInQuarters);

			details.Text = $"{selectedQuestion.CrossingName} · {status}\n" +
						   $"Repair cost  {cost}\n" +
						   $"Capacity  {selectedQuestion.Capacity} {cargo} per trip";

			var canAffordRepair = timberQuarters >= selectedQuestion.CostInQuarters;
			if (!selectedQuestion.IsOpen && !canAffordRepair)
			{
				details.Text += "\nNot enough timber to repair.";
			}

			startRepair.Disabled = selectedQuestion.IsOpen || !canAffordRepair;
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

		void CheckAnswer(int choice)
		{
			if (choice != selectedQuestion.CorrectChoice)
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
			hadWrongAnswer = false;
			usedHint = false;
			hintPanel.Hide();
			hintButton.Visible = ReferenceEquals(selectedQuestion, footbridgeQuestion);
			question.Text = selectedQuestion.Prompt;
			feedback.Text = "";

			for (int i = 0; i < answers.Length; i++)
			{
				answers[i].Text = selectedQuestion.Choices[i];
				answers[i].Disabled = false;
			}

			footbridge.Disabled = true;
			cart.Disabled = true;
			startRepair.Disabled = true;
			panel.Show();
			answers[0].GrabFocus();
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
			usedHint = true;
			hintPanel.Show();
		};

		back.Pressed += CloseChallenge;

		back.Shortcut = new Shortcut
		{
			Events = [new InputEventKey { Keycode = Key.Escape }]
		};

		confirmRepair.Pressed += () =>
		{
			if (!questionSolved || selectedQuestion.IsOpen ||
				timberQuarters < selectedQuestion.CostInQuarters)
			{
				return;
			}

			timberQuarters -= selectedQuestion.CostInQuarters;
			selectedQuestion.IsOpen = true;
			missionMap.UpdateCrossingMarkers(
				footbridgeQuestion.IsOpen, cartQuestion.IsOpen);
			repairOutcome = hadWrongAnswer || usedHint ? "Supported" : "Independent";
			timberLabel.Text = $"Timber {FormatTimber(timberQuarters)}";

			CloseChallenge();
		};

		deliverButton.Pressed += () =>
		{
			var deliveryAmount = GetDeliveryAmount();
			if (deliveryAmount <= 0)
			{
				return;
			}

			depotCrates -= deliveryAmount;
			clinicCrates += deliveryAmount;
			deliveryTrips++;

			var depotUnit = depotCrates == 1 ? "crate" : "crates";
			depotLabel.Text = $"Depot {depotCrates} {depotUnit}";
			clinicLabel.Text = $"Clinic {clinicCrates} / {requiredCrates}";

			if (clinicCrates == requiredCrates)
			{
				debriefSummary.Text =
					$"Crates delivered  {clinicCrates} / {requiredCrates}\n" +
					$"Crossing repaired  {selectedQuestion.CrossingName}\n" +
					$"Delivery trips  {deliveryTrips}\n" +
					$"Timber left  {FormatTimber(timberQuarters)}\n" +
					$"Repair question  {repairOutcome}";

				content.Hide();
				debrief.Show();
				replayButton.GrabFocus();
				return;
			}

			RefreshCrossing();
		};

		replayButton.Pressed += () => GetTree().ReloadCurrentScene();
	}

	private static string FormatTimber(int quarters)
	{
		return quarters switch
		{
			2 => "½ m",
			6 => "1½ m",
			_ => $"{quarters / 4m:0.##} m"
		};
	}
}
