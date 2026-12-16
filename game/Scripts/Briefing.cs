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
		var content = GetNode<VBoxContainer>("Page/MenuScroll/Content");
		var missionList = content.GetNode<HFlowContainer>("Missions");
		var preview = content.GetNode<MissionMapView>("Overview/Preview");
		var brief = content.GetNode<VBoxContainer>("Overview/Brief/Body");
		var title = brief.GetNode<Label>("Title");
		var briefing = brief.GetNode<Label>("Objective");
		var routeDetails = brief.GetNode<VBoxContainer>("RouteDetails");
		preview.Hide();
		var routeLines = new[]
		{
			routeDetails.GetNode<Label>("First/Row/Details"),
			routeDetails.GetNode<Label>("Second/Row/Details")
		};
		var start = brief.GetNode<Button>("Actions/StartButton");
		var resume = brief.GetNode<Button>("Actions/ResumeButton");
		var status = content.GetNode<Label>("LoadStatus");
		var store = new ClinicSaveStore(ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
		var buttonGroup = new ButtonGroup();
		MissionPackReference? selected = null;
		SavedClinicAttempt? saved = null;

		void ShowError(Exception error)
		{
			status.Text = error.Message;
			status.Show();
			GD.PushError(error.Message);
		}

		content.GetNode<Button>("Authoring/MissionEditor").Pressed += () => GodotMissionPacks.OpenEditor(GetTree());
		content.GetNode<Button>("Authoring/LocalPacks").Pressed += () => GodotMissionPacks.OpenLocalPacks(GetTree());
		content.GetNode<Button>("Authoring/Classroom").Pressed += () => GodotMissionPacks.OpenClassroom(GetTree());
		content.GetNode<Button>("Authoring/HistoryButton").Pressed += () => GodotMissionPacks.OpenHistory(GetTree());

		void Select(MissionPackReference reference, MissionPack pack, PackMission mission)
		{
			selected = reference;
			saved = null;
			status.Hide();
			title.Text = mission.Title;
			briefing.Text = mission.Briefing;
			if (mission.UsesCampaignRules)
			{
				preview.SetMission(mission);
				if (mission.Power is { } power)
				{
					routeLines[0].Text = $"Shared fuel · {CampaignCommandRunner.FormatFuel(power.Fuel.ToFuelQuarters("L"))}";
					routeLines[1].Text = string.Join(" · ", power.Sites.Select(site => $"{site.Name} · {site.RequiredHours} h"));
				}
				else
				{
					var supply = mission.Supplies!;
					routeLines[0].Text = $"Depot stock · {supply.Water} water · {supply.Blankets} blankets";
					routeLines[1].Text = string.Join(" · ", supply.Shelters.Select(site =>
						$"{site.Name} · {site.RequiredKits} {(site.RequiredKits == 1 ? "kit" : "kits")}"));
				}
			}
			else
			{
				var board = MissionPackLoader.BuildBoard(pack, mission.Id);
				preview.SetBoard(board);
				for (int index = 0; index < board.Routes.Count; index++)
				{
					var route = board.Routes[index];
					string cargo = route.Capacity == 1 ? "crate" : "crates";
					routeLines[index].Text = $"{route.Name} · {TimberLengthText.Format(route.RepairCost)} · {route.Capacity} {cargo}/trip";
				}
			}
			preview.Show();
			routeDetails.Show();
			start.Disabled = false;
			try
			{
				saved = store.LoadLatestInProgress(reference);
			}
			catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
			{
				ShowError(error);
			}
			resume.Visible = saved is not null;
		}

		void Open(SavedClinicAttempt? attempt)
		{
			if (selected is null)
			{
				return;
			}

			try
			{
				var reference = attempt is null ? selected : MissionPackLoader.ReadSavedReference(attempt.Snapshot.Metadata);
				var (pack, mission) = GodotMissionPacks.LoadMission(reference, attempt?.Snapshot.Metadata?.MissionVersion);
				GodotMissionPacks.OpenMission(GetTree(), pack, mission, attempt);
			}
			catch (Exception error) when (error is IOException or InvalidDataException)
			{
				ShowError(error);
			}
		}

		start.Disabled = true;
		resume.Hide();
		start.Pressed += () => Open(null);
		resume.Pressed += () =>
		{
			if (saved is not null)
			{
				Open(saved);
			}
		};

		try
		{
			var completed = store.LoadCompletedMissions();
			Button? first = null;
			string? prerequisite = null;
			bool unlocked = true;
			foreach (var reference in GodotMissionPacks.LoadCatalog())
			{
				var (pack, mission) = GodotMissionPacks.LoadMission(reference);
				var key = (reference.PackId, reference.MissionId);
				bool complete = completed.Contains(key);
				var button = new Button
				{
					Text = unlocked
						? mission.Title + (complete ? " · Completed" : "")
						: $"{mission.Title}\nComplete {prerequisite} to unlock",
					CustomMinimumSize = new Vector2(174, 46),
					SizeFlagsHorizontal = SizeFlags.ExpandFill,
					TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
					ToggleMode = true,
					ButtonGroup = buttonGroup,
					Disabled = !unlocked
				};
				missionList.AddChild(button);
				button.Pressed += () => Select(reference, pack, mission);
				if (first is null && unlocked)
				{
					first = button;
					button.ButtonPressed = true;
					Select(reference, pack, mission);
				}
				if (unlocked && !complete)
				{
					prerequisite = mission.Title;
				}
				unlocked &= complete;
			}
			first?.GrabFocus();
		}
		catch (Exception error) when (error is IOException or InvalidDataException or SqliteException or JsonException)
		{
			ShowError(error);
		}
	}
}
