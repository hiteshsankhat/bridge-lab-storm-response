using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.Text.Json;

public partial class Briefing : Control
{
	private const string BoardPath = "res://Scene/clinic_crossing.tscn";

	public override void _Ready()
	{
		var startButton = GetNode<Button>("Page/Content/StartButton");
		var resumeButton = GetNode<Button>("Page/Content/ResumeButton");

		startButton.Pressed += () => GetTree().ChangeSceneToFile(BoardPath);
		startButton.GrabFocus();
		resumeButton.Hide();

		var store = new ClinicSaveStore(
			ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));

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
}
