#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Microsoft.Data.Sqlite;

public partial class MissionHistory : Control
{
    public override void _Ready()
    {
        var page = MenuPage.Mount(this, "Mission history");
        page.Back.GrabFocus();
        MenuPage.AddText(page.Body, "Recent campaign attempts and skill results.", "Subheading");
        var store = new ClinicSaveStore(ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
        try
        {
            var entries = store.LoadRecentAttempts().Concat(store.LoadRecentAttempts(completedOnly: true))
                .DistinctBy(entry => entry.Attempt.AttemptId).OrderByDescending(entry => entry.UpdatedAt).ToArray();
            if (entries.Length == 0)
            {
                var empty = MenuPage.AddCard(page.Body);
                MenuPage.AddText(empty, "No mission attempts yet", "SectionTitle");
                MenuPage.AddText(empty, "Start a campaign mission to see your attempt here.", "Muted");
                return;
            }

            var titles = ReadTitles();
            foreach (var entry in entries)
                AddAttempt(page.Body, entry, titles);
        }
        catch (Exception error) when (error is SqliteException or JsonException or IOException or InvalidDataException or InvalidOperationException)
        {
            page.ShowStatus("Could not load mission history.", warning: true);
            GD.PushWarning(error.Message);
        }
    }

    private static Dictionary<(string Pack, string Mission), string> ReadTitles()
    {
        var titles = new Dictionary<(string, string), string>();
        try
        {
            foreach (var reference in GodotMissionPacks.LoadCatalog())
            {
                var (_, mission) = GodotMissionPacks.LoadMission(reference);
                titles[(reference.PackId, reference.MissionId)] = mission.Title;
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            GD.PushWarning($"Some mission titles are unavailable. {error.Message}");
        }
        return titles;
    }

    private static void AddAttempt(Container parent, ClinicHistoryEntry entry,
        IReadOnlyDictionary<(string Pack, string Mission), string> titles)
    {
        var attempt = entry.Attempt;
        var metadata = attempt.Snapshot.Metadata;
        var key = (metadata?.PackId ?? "bridge-lab-core", metadata?.MissionId ?? "clinic-crossing");
        string title = titles.GetValueOrDefault(key, key.Item2);
        var (state, style) = attempt.IsComplete ? ("Completed", "StatusOpen") :
            attempt.Snapshot.Campaign?.DeadEnd is not null ? ("Dead end", "StatusBlocked") : ("Unfinished", "MetricCard");

        var card = MenuPage.AddCard(parent);
        var heading = new HFlowContainer();
        card.AddChild(heading);
        var details = new VBoxContainer { CustomMinimumSize = new Vector2(192, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        details.AddThemeConstantOverride("separation", 2);
        heading.AddChild(details);
        MenuPage.AddText(details, title, "SectionTitle");
        MenuPage.AddText(details, $"Last played {entry.UpdatedAt.ToLocalTime():g}", "Muted");
        var badge = new PanelContainer { ThemeTypeVariation = style, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        heading.AddChild(badge);
        badge.AddChild(new Label { Text = state, ThemeTypeVariation = "MetricLabel" });

        string skills = ReadSkills(attempt);
        if (skills.Length > 0)
        {
            card.AddChild(new HSeparator());
            MenuPage.AddText(card, skills);
        }
    }

    private static string ReadSkills(SavedClinicAttempt attempt)
    {
        if (attempt.Snapshot.Campaign is { } campaign)
            return FormatSkills(campaign.Results.Select(result => (result.SkillId, result.Outcome)));

        var jobs = (attempt.Snapshot.ClosedJobs ?? []).Where(entry => entry.Job.IsSolved)
            .DistinctBy(entry => entry.Job.JobRunId ?? entry.Job.Crossing.ToString()).ToArray();
        if (jobs.Length == 0)
            return attempt.RepairOutcome;

        try
        {
            var board = GodotMissionPacks.Load(attempt);
            return FormatSkills(jobs.Select(entry =>
                (board.GetRoute(entry.Job.Crossing).Challenge.SkillId, entry.Job.Outcome)));
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return "Skill details unavailable.";
        }
    }

    public static string FormatSkills(IEnumerable<(string SkillId, string Outcome)> outcomes) =>
        string.Join("\n", outcomes.GroupBy(entry => entry.SkillId).OrderBy(group => group.Key).Select(group =>
            $"{SkillName(group.Key)} · Independent {group.Count(entry => entry.Outcome == "Independent")}" +
            $" · Supported {group.Count(entry => entry.Outcome == "Supported")}"));

    private static string SkillName(string id) => id switch
    {
        "equivalent_fractions" => "Equivalent fractions",
        "fraction_addition" => "Fraction addition",
        "fraction_subtraction" => "Fraction subtraction",
        "unit_rates" => "Unit rates",
        "scaling_ratios" => "Scaling ratios",
        _ => id.Replace('_', ' ')
    };
}
