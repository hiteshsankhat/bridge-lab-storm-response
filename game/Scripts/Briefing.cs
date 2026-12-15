#nullable enable
using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public partial class Briefing : Control
{
	public override void _Ready()
	{
		var startButton = GetNode<Button>("Page/Content/StartButton");
		var resumeButton = GetNode<Button>("Page/Content/ResumeButton");
		var historyButton = GetNode<Button>("Page/Content/HistoryButton");
		var historyText = GetNode<RichTextLabel>("Page/Content/HistoryText");

		var loadStatus = GetNode<Label>("Page/Content/LoadStatus");
		loadStatus.Hide();
		startButton.Disabled = true;
		resumeButton.Hide();

		void ShowLoadError(string message)
		{
			loadStatus.Text = message;
			loadStatus.Show();
			GD.PushError(message);
		}

		void OpenBoard(ClinicBoardDefinition board, SavedClinicAttempt? attempt = null)
		{
			try
			{
				GodotMissionPacks.OpenBoard(GetTree(), board, attempt);
			}
			catch (Exception error) when (error is IOException or InvalidDataException)
			{
				ShowLoadError(error.Message);
			}
		}

		try
		{
			var board = GodotMissionPacks.Load();
			GetNode<Label>("Page/Content/Title").Text = board.Title;
			GetNode<Label>("Page/Content/Objective").Text = board.Briefing;
			GetNode<Label>("Page/Content/FootRoute").Text =
				FormatRoute(board.GetRoute(CrossingId.Footbridge));
			GetNode<Label>("Page/Content/CartRoute").Text =
				FormatRoute(board.GetRoute(CrossingId.CartCrossing));
			startButton.Disabled = false;
			startButton.Pressed += () => OpenBoard(board);
			startButton.GrabFocus();
		}
		catch (Exception error) when (error is IOException or InvalidDataException)
		{
			ShowLoadError(error.Message);
		}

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
			if (startButton.Disabled)
			{
				resumeButton.GrabFocus();
			}
			resumeButton.Pressed += () =>
			{
				try
				{
					OpenBoard(GodotMissionPacks.Load(saved), saved);
				}
				catch (Exception error) when (error is IOException or InvalidDataException)
				{
					ShowLoadError(error.Message);
				}
			};
		}
		catch (Exception error) when (
			error is SqliteException or JsonException or InvalidOperationException)
		{
			ShowLoadError($"Could not load the saved mission: {error.Message}");
		}
	}

	private static string FormatRoute(ClinicRouteDefinition route)
	{
		var unit = route.Capacity == 1 ? "crate" : "crates";
		return $"{route.Name} · {TimberLengthText.Format(route.RepairCost)} · {route.Capacity} {unit} per trip";
	}

	private static string FormatHistoryEntry(ClinicHistoryEntry entry)
	{
		var attempt = entry.Attempt;
		var delivered = attempt.Snapshot.ClinicCrates;
		var required = attempt.Snapshot.RequiredCrates;
		var status = delivered >= required ? "Completed" : "Unfinished";
		var outcome = string.IsNullOrEmpty(attempt.RepairOutcome) ? "" : $" · {attempt.RepairOutcome}";

		return $"{entry.UpdatedAt.ToLocalTime():g} · {status} · {delivered}/{required} crates{outcome}";
	}
}
