using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.Linq;
using System.Text.Json;

public partial class Briefing : Control
{
	private const string BoardPath = "res://Scene/clinic_crossing.tscn";

	public override void _Ready()
	{
		var startButton = GetNode<Button>("Page/Content/StartButton");
		var resumeButton = GetNode<Button>("Page/Content/ResumeButton");
		var historyButton = GetNode<Button>("Page/Content/HistoryButton");
		var historyText = GetNode<RichTextLabel>("Page/Content/HistoryText");

		startButton.Pressed += () => GetTree().ChangeSceneToFile(BoardPath);
		startButton.GrabFocus();
		resumeButton.Hide();

		var store = new ClinicSaveStore(
			ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));

		historyButton.Toggled += showHistory =>
		{
			historyText.Visible = showHistory;
			if (!showHistory)
			{
				return;
			}

			try
			{
				var attempts = store.LoadRecentAttempts();
				historyText.Text = attempts.Count == 0
					? "No mission attempts yet."
					: string.Join("\n\n", attempts.Select(FormatHistoryEntry));
				historyText.ScrollToLine(0);
			}
			catch (Exception error) when (
				error is SqliteException or JsonException or InvalidOperationException or ArgumentOutOfRangeException)
			{
				historyText.Text = "Could not load mission history.";
				GD.PushError($"Could not load mission history: {error.Message}");
			}
		};

		try
		{
			var saved = store.LoadLatestInProgress();
			if (saved is null)
			{
				return;
			}

			resumeButton.Show();
			resumeButton.Pressed += () =>
			{
				var board = GD.Load<PackedScene>(BoardPath).Instantiate<ClinicCrossing>();
				board.ResumeAttempt = saved;

				var result = GetTree().ChangeSceneToNode(board);
				if (result != Error.Ok)
				{
					board.Free();
					GD.PushError($"Could not open the saved mission: {result}");
				}
			};
		}
		catch (Exception error) when (
			error is SqliteException or JsonException or InvalidOperationException)
		{
			GD.PushError($"Could not load the saved mission: {error.Message}");
		}
	}

	private static string FormatHistoryEntry(ClinicHistoryEntry entry)
	{
		var attempt = entry.Attempt;
		var delivered = attempt.Snapshot.ClinicCrates;
		var required = ClinicMissionState.RequiredCrates;
		var status = delivered == required ? "Completed" : "Unfinished";
		var outcome = string.IsNullOrEmpty(attempt.RepairOutcome) ? "" : $" · {attempt.RepairOutcome}";

		return $"{entry.UpdatedAt.ToLocalTime():g} · {status} · {delivered}/{required} crates{outcome}";
	}
}
