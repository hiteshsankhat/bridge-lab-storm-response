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
        var page = MenuPage.Mount(this, "Local packs");
        (MissionPack Pack, PackMission Mission)[] entries;
        try
        {
            entries = GodotMissionPacks.LoadLocalPacks()
                .SelectMany(pack => pack.Missions.Select(mission => (Pack: pack, Mission: mission))).ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            page.ShowStatus($"Could not read local packs. {error.Message}", warning: true);
            page.Back.GrabFocus();
            return;
        }

        if (entries.Length == 0)
        {
            var empty = MenuPage.AddCard(page.Body);
            MenuPage.AddText(empty, "No exported missions yet", "SectionTitle");
            MenuPage.AddText(empty, "Export a validated mission from the Mission Editor to play it here.", "Subheading");
            var editor = MenuPage.AddAction(empty, "Open Mission Editor", primary: true);
            editor.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            editor.Pressed += () => GodotMissionPacks.OpenEditor(GetTree());
            editor.GrabFocus();
            return;
        }

        var layout = new HFlowContainer();
        page.Body.AddChild(layout);
        var details = MenuPage.AddCard(layout, minimumWidth: 296);
        MenuPage.AddText(details, "Exported mission", "SectionTitle");
        var list = new OptionButton
        {
            CustomMinimumSize = new Vector2(0, 42),
            FitToLongestItem = false,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        details.AddChild(list);
        foreach (var (pack, mission) in entries)
            list.AddItem($"{mission.Title} · {pack.Id} v{pack.Version}");

        details.AddChild(new HSeparator());
        var title = MenuPage.AddText(details, "", "Prompt");
        var version = MenuPage.AddText(details, "", "Muted");
        var briefing = MenuPage.AddText(details, "", "Subheading");
        var actions = new HFlowContainer();
        details.AddChild(actions);
        var start = MenuPage.AddAction(actions, "Play exported mission", primary: true);
        var resume = MenuPage.AddAction(actions, "Resume saved attempt");
        var mapCard = MenuPage.AddCard(layout, minimumWidth: 282);
        MenuPage.AddText(mapCard, "Mission map", "SectionTitle");
        var preview = new MissionMapView
        {
            CustomMinimumSize = new Vector2(240, 300),
            ClipContents = true,
            MouseFilter = MouseFilterEnum.Ignore
        };
        mapCard.AddChild(preview);

        var launch = GodotMissionPacks.LocalLaunch();
        var store = new ClinicSaveStore(launch.DatabasePath);
        SavedClinicAttempt? saved = null;
        void Select(int index)
        {
            var (pack, mission) = entries[index];
            page.ShowStatus("");
            title.Text = mission.Title;
            version.Text = $"{pack.Id} · Pack version {pack.Version}";
            briefing.Text = mission.Briefing;
            if (mission.UsesCampaignRules)
                preview.SetMission(mission);
            else
                preview.SetBoard(MissionPackLoader.BuildBoard(pack, mission.Id));

            saved = null;
            try
            {
                saved = store.LoadLatestInProgress(new(pack.Id, pack.Version, mission.Id));
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                page.ShowStatus($"Could not read the saved attempt. {error.Message}", warning: true);
            }
            resume.Visible = saved is not null;
            if (saved?.Snapshot.Metadata is { } metadata && metadata.PackVersion != pack.Version)
                resume.Text = $"Resume saved attempt · v{metadata.PackVersion}";
            else
                resume.Text = "Resume saved attempt";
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
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                page.ShowStatus(error.Message, warning: true);
            }
        }

        list.Select(0);
        Select(0);
        list.GrabFocus();
        list.ItemSelected += index => Select((int)index);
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
