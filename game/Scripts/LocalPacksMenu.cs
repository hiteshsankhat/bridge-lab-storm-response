#nullable enable

using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public partial class LocalPacksMenu : Control
{
    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var page = new MarginContainer();
        AddChild(page);
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "top", "right", "bottom" })
        {
            page.AddThemeConstantOverride($"margin_{side}", 24);
        }
        var scroll = new ScrollContainer { FollowFocus = true };
        page.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(content);
        var title = new Label { Text = "Local Packs" };
        title.AddThemeFontSizeOverride("font_size", 30);
        content.AddChild(title);
        var list = new OptionButton();
        content.AddChild(list);
        var details = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        content.AddChild(details);
        var start = new Button { Text = "Play exported mission", Disabled = true };
        var resume = new Button { Text = "Resume exported mission", Visible = false };
        var back = new Button { Text = "Mission selection" };
        content.AddChild(start);
        content.AddChild(resume);
        content.AddChild(back);
        back.Pressed += () => GetTree().ChangeSceneToFile(GodotMissionPacks.BriefingPath);

        var launch = GodotMissionPacks.LocalLaunch();
        var store = new ClinicSaveStore(launch.DatabasePath);
        var entries = GodotMissionPacks.LoadLocalPacks()
            .SelectMany(pack => pack.Missions.Select(mission => (Pack: pack, Mission: mission))).ToArray();
        foreach (var entry in entries)
        {
            list.AddItem($"{entry.Mission.Title} · {entry.Pack.Id} v{entry.Pack.Version}");
        }
        if (entries.Length == 0)
        {
            list.Hide();
            details.Text = "Export a validated mission from the Mission Editor to play it here.";
            back.GrabFocus();
            return;
        }

        SavedClinicAttempt? saved = null;
        void Select(int index)
        {
            var (pack, mission) = entries[index];
            details.Text = mission.Briefing;
            saved = null;
            try
            {
                saved = store.LoadLatestInProgress(new(pack.Id, pack.Version, mission.Id));
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                details.Text = error.Message;
            }
            resume.Visible = saved is not null;
            if (saved?.Snapshot.Metadata is { } metadata)
            {
                resume.Text = $"Resume exported mission · v{metadata.PackVersion}";
            }
        }

        void Open(SavedClinicAttempt? attempt)
        {
            var (pack, mission) = entries[list.Selected];
            try
            {
                if (attempt is not null)
                {
                    (pack, mission) = GodotMissionPacks.LoadLocalMission(
                        MissionPackLoader.ReadSavedReference(attempt.Snapshot.Metadata), attempt.Snapshot.Metadata?.MissionVersion);
                }
                GodotMissionPacks.OpenMission(GetTree(), pack, mission, attempt, launch);
            }
            catch (Exception error) when (error is IOException or InvalidDataException)
            {
                details.Text = error.Message;
            }
        }

        list.Select(0);
        Select(0);
        list.GrabFocus();
        list.ItemSelected += index => Select((int)index);
        start.Disabled = false;
        start.Pressed += () => Open(null);
        resume.Pressed += () =>
        {
            if (saved is not null)
            {
                Open(saved);
            }
        };
    }
}
