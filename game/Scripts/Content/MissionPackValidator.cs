#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;

public static class MissionPackValidator
{
    public static void Validate(MissionPack pack, Func<string, bool> assetExists)
    {
        RequireId(pack.Id, "pack ID");
        Require(pack.Version > 0, "pack version must be positive.");
        Require(MissionPackLoader.SupportsSchema(pack.SchemaVersion),
            $"unsupported schema version {pack.SchemaVersion}.");

        var skills = Index(pack.Skills, skill => skill.Id, "skills");
        var challenges = Index(pack.Challenges, challenge => challenge.Id, "challenges");
        var missions = Index(pack.Missions, mission => mission.Id, "missions");
        Require(missions.Count > 0, "the pack must contain a mission.");

        ValidatePrerequisites(skills, skill => skill.PrerequisiteIds, "skills");
        foreach (var challenge in challenges.Values)
        {
            RequireReference(skills, challenge.SkillId, $"challenge '{challenge.Id}' skill");
            ValidateAnswer(challenge);
            if (challenge.OpeningVariantIds is { } variants)
            {
                Require(!challenge.PracticeOnly && variants.Distinct(StringComparer.Ordinal).Count() == variants.Length,
                    $"challenge '{challenge.Id}' must list distinct opening variants.");
                foreach (string id in variants)
                {
                    var variant = RequireReference(challenges, id, $"challenge '{challenge.Id}' opening variant");
                    Require(id != challenge.Id && !variant.PracticeOnly && variant.OpeningVariantIds is null &&
                        variant.SkillId == challenge.SkillId && variant.Answer.Type == challenge.Answer.Type &&
                        variant.Answer.Expected.EqualsAmount(challenge.Answer.Expected),
                        $"opening variant '{id}' must keep the skill, answer type, and exact answer of '{challenge.Id}'.");
                }
            }
        }

        foreach (var group in challenges.Values.Where(challenge => challenge.VariantGroupId is not null)
            .GroupBy(challenge => challenge.VariantGroupId!, StringComparer.Ordinal))
        {
            RequireId(group.Key, "variant group ID");
            var first = group.First();
            Require(group.All(challenge => !challenge.PracticeOnly && challenge.SkillId == first.SkillId &&
                challenge.Answer.Expected.EqualsAmount(first.Answer.Expected)),
                $"variant group '{group.Key}' must use the same skill and expected answer for every retry question.");
        }

        foreach (var mission in missions.Values)
        {
            Require(!mission.UsesCampaignRules || pack.SchemaVersion >= 2,
                $"mission '{mission.Id}' requires schema version 2.");
            ValidateMission(mission, challenges, assetExists);
        }
    }

    internal static void RequireId(string? id, string field)
    {
        Require(!string.IsNullOrEmpty(id) &&
            id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'),
            $"{field} must contain only letters, digits, underscores or hyphens.");
    }

    private static void ValidateAnswer(PackChallenge challenge)
    {
        var field = $"challenge '{challenge.Id}'";
        Require(!string.IsNullOrWhiteSpace(challenge.Prompt) &&
            !string.IsNullOrWhiteSpace(challenge.RetryFeedback) &&
            !string.IsNullOrWhiteSpace(challenge.SuccessFeedback),
            $"{field} needs a prompt, retry feedback and success feedback.");

        var answer = challenge.Answer;
        ValidateFraction(answer.Expected, $"{field} expected answer");
        switch (answer.Type)
        {
            case PackAnswer.MultipleChoice:
                ValidateOptions(answer, field);
                break;
            case PackAnswer.ExactFraction:
                Require(answer.CorrectOptionId is null && answer.Options.Length == 0,
                    $"{field} exact fractions must have a null correct_option_id and an empty options array.");
                break;
            default:
                throw new InvalidDataException($"{field} has unsupported answer type '{answer.Type}'.");
        }

        if (challenge.VisualModel is { } visual)
        {
            Require(!string.IsNullOrWhiteSpace(challenge.Hint), $"{field} needs hint text for its visual model.");
            ValidateVisual(visual, answer.Expected, field);
        }
    }

    private static void ValidateOptions(PackAnswer answer, string field)
    {
        var options = Index(answer.Options, option => option.Id, $"{field} options");
        Require(options.Count is >= 2 and <= 3, $"{field} needs two or three choices.");
        var correct = RequireReference(options, answer.CorrectOptionId, $"{field} correct option");
        foreach (var option in options.Values)
        {
            ValidateFraction(option.Value, $"{field} option '{option.Id}'");
            Require(option.Value.Unit == answer.Expected.Unit,
                $"{field} option '{option.Id}' must use the expected answer's unit.");
            if (option.MisconceptionId is not null)
            {
                RequireId(option.MisconceptionId, $"{field} option '{option.Id}' misconception ID");
                Require(option.Id != correct.Id, $"{field} misconception tags belong on incorrect options.");
            }
        }

        Require(correct.Value.EqualsAmount(answer.Expected) &&
            options.Values.Count(option => option.Value.EqualsAmount(answer.Expected)) == 1,
            $"{field} must have exactly one choice equivalent to the expected answer, and its ID must be correct_option_id.");
    }

    private static void ValidateVisual(PackVisualModel visual, PackFraction expected, string field)
    {
        switch (visual.Type)
        {
            case "number_line":
                ValidateNumberLine(visual, expected, field);
                break;
            case "measurement_strip":
                var segments = visual.Segments.GetValueOrDefault();
                var marked = visual.HighlightedSegments.GetValueOrDefault(-1);
                var step = GetLengthStep(visual, field);
                Require(segments > 0 && marked >= 0 && marked <= segments &&
                    (long)step * segments <= int.MaxValue,
                    $"{field} measurement strip needs a positive segment count and a valid highlighted count.");
                break;
            case "ratio_table":
                Require(visual.ColumnLabels is { Length: 2 } &&
                    visual.ColumnLabels.All(label => !string.IsNullOrWhiteSpace(label)) &&
                    visual.Rows is { Length: > 0 } && visual.Rows.All(row =>
                        row is { Length: 2 } && row.All(cell => !string.IsNullOrWhiteSpace(cell))),
                    $"{field} ratio table needs two column labels and two values in each row.");
                break;
            default:
                throw new InvalidDataException($"{field} has unsupported visual model '{visual.Type}'.");
        }
    }

    private static int GetLengthStep(PackVisualModel visual, string field)
    {
        Require(visual.Step is { Numerator: > 0 }, $"{field} visual model needs a positive length step.");
        return visual.Step.ToTimber().Quarters;
    }

    private static void ValidateNumberLine(PackVisualModel visual, PackFraction expected, string field)
    {
        var step = GetLengthStep(visual, field);
        Require(visual.Jumps is { Length: > 0 } && visual.Jumps.All(jump => jump > 0),
            $"{field} number-line jumps must be positive.");
        long total = 0;
        foreach (var jump in visual.Jumps)
        {
            total += (long)step * jump;
            Require(total <= int.MaxValue, $"{field} number line is too long.");
        }

        Require(total == expected.ToTimber().Quarters,
            $"{field} number-line jumps must add up to the expected answer.");
    }

    private static void ValidateFraction(PackFraction fraction, string field)
    {
        Require(!string.IsNullOrWhiteSpace(fraction.Unit), $"{field} needs a unit.");
        Require(fraction.Numerator >= 0 && fraction.Denominator > 0,
            $"{field} needs a non-negative numerator and a positive denominator.");
    }

    private static void ValidateMission(PackMission mission,
        IReadOnlyDictionary<string, PackChallenge> challenges, Func<string, bool> assetExists)
    {
        var field = $"mission '{mission.Id}'";
        Require(mission.Version > 0 && !string.IsNullOrWhiteSpace(mission.Title) &&
            !string.IsNullOrWhiteSpace(mission.Briefing), $"{field} needs a version, title and briefing.");
        Require(mission.Width > 0 && mission.Height > 0 && mission.Tiles.Length == mission.Height &&
            mission.Tiles.All(row => row is not null && row.Length == mission.Width && row.All(c => c is '.' or '~')),
            $"{field} grid must match its width and height and contain only land (.) and water (~).");

        var sites = Index(mission.Sites, site => site.Id, $"{field} sites");
        var routes = Index(mission.Routes, route => route.Id, $"{field} routes");
        var jobs = Index(mission.Jobs, job => job.Id, $"{field} jobs");
        var objectives = Index(mission.Objectives, objective => objective.Id, $"{field} objectives");

        foreach (var site in sites.Values)
        {
            CheckCell(site.Position, mission, $"{field} site '{site.Id}'");
        }

        Require(sites.Values.Select(site => site.Position).Distinct().Count() == sites.Count,
            $"{field} sites must occupy separate cells.");

        foreach (var route in routes.Values)
        {
            ValidateRoute(route, mission, sites);
        }

        foreach (var path in mission.AssetPaths ?? [])
        {
            Require(IsResourcePath(path), $"{field} asset paths must use res:// and stay inside the game folder.");
            Require(assetExists(path), $"{field} references missing asset '{path}'.");
        }

        if (mission.UsesCampaignRules)
        {
            Require(jobs.Count == 0 && objectives.Count == 0 && mission.InitialStock is null,
                $"{field} must define its jobs, targets and stock in its power or supplies data.");
            ValidateCampaignMission(mission, sites, routes, challenges, field);
            return;
        }

        Require(sites.Count == 2 && sites.ContainsKey("depot") && sites.ContainsKey("clinic"),
            $"{field} requires the 'depot' and 'clinic' sites for Clinic Crossing.");
        Require(routes.Count == 2 && routes.ContainsKey("footbridge") && routes.ContainsKey("cart-crossing"),
            $"{field} requires the 'footbridge' and 'cart-crossing' routes for Clinic Crossing.");

        foreach (var route in mission.Routes)
        {
            Require(!mission.Routes.Any(other => other.Id != route.Id && route.Cells.Contains(other.CrossingCell)),
                $"{field} route '{route.Id}' passes through another route's crossing.");
        }

        var repairTargets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var job in jobs.Values)
        {
            var jobField = $"{field} job '{job.Id}'";
            RequireReference(routes, job.RouteId, $"{jobField} route");
            var challenge = RequireReference(challenges, job.ChallengeId, $"{jobField} challenge");
            Require(!challenge.PracticeOnly, $"{jobField} must start with a repair question.");
            Require(repairTargets.Add(job.RouteId), $"{field} has multiple repair jobs for route '{job.RouteId}'.");
            Require(job.RepairCost.ToTimber().Quarters > 0, $"{jobField} repair cost must be positive.");
            Require(job.RepairCost.EqualsAmount(challenge.Answer.Expected),
                $"{jobField} repair cost must equal its challenge's expected answer.");
        }

        Require(repairTargets.Count == routes.Count, $"{field} needs one repair job for each route.");
        ValidatePrerequisites(jobs, job => job.PrerequisiteIds, $"{field} jobs");

        Require(objectives.Values.Any(objective => objective.Required), $"{field} needs a required objective.");
        foreach (var objective in objectives.Values)
        {
            RequireReference(sites, objective.SiteId, $"{field} objective '{objective.Id}' site");
            Require(objective.Kind == "deliver_crates" && objective.SiteId == "clinic" && objective.Crates > 0,
                $"{field} objective '{objective.Id}' must deliver a positive number of crates to the clinic.");
        }

        ValidatePrerequisites(objectives, objective => objective.PrerequisiteIds, $"{field} objectives");
        Require(mission.InitialStock is { DepotCrates: >= 0, ClinicCrates: >= 0 },
            $"{field} starting crate counts must be non-negative.");
        mission.InitialStock.Timber.ToTimber();
    }

    private static void ValidateCampaignMission(PackMission mission, Dictionary<string, PackSite> sites,
        Dictionary<string, PackRoute> routes, IReadOnlyDictionary<string, PackChallenge> challenges, string field)
    {
        Require(sites.ContainsKey("depot") && !(mission.Power is not null && mission.Supplies is not null),
            $"{field} requires a depot and either power or supply data.");
        var markers = new HashSet<string>(StringComparer.Ordinal) { "D" };
        if (mission.Power is { } power)
        {
            var targets = Index(power.Sites, site => site.SiteId, $"{field} power sites");
            Require(targets.Count > 0 && targets.Count == sites.Count - 1 && routes.Count == 0,
                $"{field} must specify power for every site except the depot.");
            long requiredFuel = 0;
            foreach (var site in targets.Values)
            {
                CheckTarget(site.SiteId, site.Name, site.Marker, site.ChallengeId);
                int rate = site.Rate.ToFuelQuarters("L/h");
                Require(rate > 0 && site.RequiredHours > 0 && site.MaxHours >= site.RequiredHours &&
                    (long)rate * site.MaxHours <= int.MaxValue,
                    $"{field} '{site.SiteId}' needs a positive rate and a valid runtime range.");
                requiredFuel += (long)rate * site.RequiredHours;
            }
            Require(requiredFuel <= power.Fuel.ToFuelQuarters("L"),
                $"{field} starts with insufficient fuel for its required runtimes.");
            return;
        }

        var supply = mission.Supplies!;
        var shelters = Index(supply.Shelters, shelter => shelter.SiteId, $"{field} shelters");
        Require(shelters.Count > 0 && shelters.Count == sites.Count - 1 &&
            routes.Values.All(route => shelters.ContainsKey(route.To)),
            $"{field} must specify a recipe for every shelter and end routes at a shelter.");
        CheckChallenge(supply.RouteChallengeId);
        var bonus = RequireReference(routes, supply.BonusRouteId, $"{field} bonus route");
        long water = 0;
        long blankets = 0;
        foreach (var shelter in shelters.Values)
        {
            CheckTarget(shelter.SiteId, shelter.Name, shelter.Marker, shelter.ChallengeId);
            Require(shelter.WaterPerKit > 0 && shelter.BlanketsPerKit > 0 && shelter.RequiredKits > 0,
                $"{field} '{shelter.SiteId}' needs positive kit quantities.");
            Require(routes.Values.Any(route => route.To == shelter.SiteId && route.InitialStatus == "open"),
                $"{field} '{shelter.SiteId}' has no open supply route.");
            water += (long)shelter.WaterPerKit * shelter.RequiredKits;
            blankets += (long)shelter.BlanketsPerKit * shelter.RequiredKits;
        }
        Require(water <= supply.Water && blankets <= supply.Blankets,
            $"{field} starts with insufficient stock for its required kits.");
        Require(bonus.InitialStatus == "open" && bonus.Capacity >= shelters[bonus.To].RequiredKits,
            $"{field} bonus route must carry its shelter's full order in one trip.");

        void CheckTarget(string id, string name, string marker, string challengeId)
        {
            RequireReference(sites, id, $"{field} target site");
            Require(id != "depot" && !string.IsNullOrWhiteSpace(name) && marker.Length == 1 &&
                char.IsAsciiLetterUpper(marker[0]) && markers.Add(marker),
                $"{field} '{id}' needs a name and a distinct uppercase map marker.");
            CheckChallenge(challengeId);
        }

        void CheckChallenge(string id)
        {
            var challenge = RequireReference(challenges, id, $"{field} challenge");
            Require(!challenge.PracticeOnly && challenge.Answer.Type == PackAnswer.ExactFraction,
                $"{field} challenge '{id}' must accept an exact fraction.");
        }
    }

    private static void ValidateRoute(PackRoute route, PackMission mission, Dictionary<string, PackSite> sites)
    {
        var field = $"mission '{mission.Id}' route '{route.Id}'";
        var from = RequireReference(sites, route.From, $"{field} origin");
        var to = RequireReference(sites, route.To, $"{field} destination");
        Require(from.Id == "depot" && to.Id != "depot" && (mission.UsesCampaignRules || to.Id == "clinic"),
            $"{field} must connect the depot to a destination site.");
        Require(route.Capacity > 0 && !string.IsNullOrWhiteSpace(route.Name) &&
            route.InitialStatus is "open" or "blocked", $"{field} needs a name, positive capacity and valid status.");
        Require(route.Cells.Length >= 3 && route.Cells[0] == from.Position && route.Cells[^1] == to.Position,
            $"{field} cells must connect its sites in order.");
        CheckCell(route.CrossingCell, mission, $"{field} crossing");
        Require(route.CrossingCell != from.Position && route.CrossingCell != to.Position &&
            route.Cells.Contains(route.CrossingCell), $"{field} crossing must be on the route between sites.");

        for (int index = 0; index < route.Cells.Length; index++)
        {
            var cell = route.Cells[index];
            CheckCell(cell, mission, field);
            if (index > 0)
            {
                var previous = route.Cells[index - 1];
                Require(Math.Abs((long)previous.X - cell.X) + Math.Abs((long)previous.Y - cell.Y) == 1,
                    $"{field} cells must form a continuous orthogonal path.");
            }
        }
    }

    private static void CheckCell(ClinicCell cell, PackMission mission, string field) =>
        Require(cell.X >= 0 && cell.Y >= 0 && cell.X < mission.Width && cell.Y < mission.Height,
            $"{field} has a cell outside the grid at ({cell.X}, {cell.Y}).");

    private static bool IsResourcePath(string? path) =>
        path is not null && path.StartsWith("res://", StringComparison.Ordinal) &&
        !path.Contains('\\') && !path[6..].Contains(':') &&
        path[6..].Split('/').All(segment => segment is not ("" or "." or ".."));

    private static Dictionary<string, T> Index<T>(T[] items, Func<T, string> getId, string scope)
        where T : class
    {
        var index = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            Require(item is not null, $"{scope} cannot contain a null item.");
            var id = getId(item);
            RequireId(id, $"{scope} ID");
            Require(index.TryAdd(id, item), $"{scope} contains duplicate ID '{id}'.");
        }

        return index;
    }

    private static T RequireReference<T>(IReadOnlyDictionary<string, T> index, string? id, string field)
    {
        Require(id is not null, $"{field} needs an ID.");
        if (!index.TryGetValue(id, out var target))
        {
            throw new InvalidDataException($"{field} references unknown ID '{id}'.");
        }

        return target;
    }

    private static void ValidatePrerequisites<T>(
        Dictionary<string, T> index, Func<T, string[]> prerequisites, string scope)
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var checkedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in index.Keys)
        {
            Visit(id);
        }

        void Visit(string id)
        {
            if (checkedIds.Contains(id))
            {
                return;
            }

            Require(visiting.Add(id), $"{scope} has a prerequisite cycle at '{id}'.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dependency in prerequisites(index[id]))
            {
                RequireReference(index, dependency, $"{scope} prerequisite of '{id}'");
                Require(seen.Add(dependency), $"{scope} repeats prerequisite '{dependency}' for '{id}'.");
                Visit(dependency);
            }

            visiting.Remove(id);
            checkedIds.Add(id);
        }
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
