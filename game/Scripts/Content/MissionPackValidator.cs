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
        Require(pack.SchemaVersion == MissionPackLoader.SupportedSchema,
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
        }

        foreach (var mission in missions.Values)
        {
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
        Require(answer.Type == "multiple_choice", $"{field} has unsupported answer type '{answer.Type}'.");
        ValidateFraction(answer.Expected, $"{field} expected answer");
        var options = Index(answer.Options, option => option.Id, $"{field} options");
        Require(options.Count is >= 2 and <= 3, $"{field} needs two or three choices.");
        var correct = RequireReference(options, answer.CorrectOptionId, $"{field} correct option");
        foreach (var option in options.Values)
        {
            ValidateFraction(option.Value, $"{field} option '{option.Id}'");
        }

        Require(correct.Value.EqualsAmount(answer.Expected) &&
            options.Values.Count(option => option.Value.EqualsAmount(answer.Expected)) == 1,
            $"{field} must have exactly one choice equivalent to the expected answer, and its ID must be correct_option_id.");

        if (challenge.VisualModel is not { } visual)
        {
            return;
        }

        Require(visual.Type == "number_line", $"{field} has unsupported visual model '{visual.Type}'.");
        Require(!string.IsNullOrWhiteSpace(challenge.Hint), $"{field} needs hint text for its number line.");
        ValidateFraction(visual.Step, $"{field} number-line step");
        Require(visual.Step.Numerator > 0 && visual.Jumps.Length > 0 && visual.Jumps.All(jump => jump > 0),
            $"{field} number-line steps and jumps must be positive.");
        var step = visual.Step.ToTimber().Quarters;
        long total = 0;
        foreach (var jump in visual.Jumps)
        {
            total += (long)step * jump;
            Require(total <= int.MaxValue, $"{field} number line is too long.");
        }

        Require(total == answer.Expected.ToTimber().Quarters,
            $"{field} number-line jumps must add up to the expected answer.");
    }

    private static void ValidateFraction(PackFraction fraction, string field)
    {
        Require(fraction.Unit == "m", $"{field} must use metres (m).");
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

        Require(sites.Count == 2 && sites.ContainsKey("depot") && sites.ContainsKey("clinic"),
            $"{field} requires the 'depot' and 'clinic' sites for Clinic Crossing.");
        Require(routes.Count == 2 && routes.ContainsKey("footbridge") && routes.ContainsKey("cart-crossing"),
            $"{field} requires the 'footbridge' and 'cart-crossing' routes for Clinic Crossing.");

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
        Require(mission.InitialStock.DepotCrates >= 0 && mission.InitialStock.ClinicCrates >= 0,
            $"{field} starting crate counts must be non-negative.");
        mission.InitialStock.Timber.ToTimber();

        foreach (var path in mission.AssetPaths ?? [])
        {
            Require(IsResourcePath(path), $"{field} asset paths must use res:// and stay inside the game folder.");
            Require(assetExists(path), $"{field} references missing asset '{path}'.");
        }
    }

    private static void ValidateRoute(PackRoute route, PackMission mission, Dictionary<string, PackSite> sites)
    {
        var field = $"mission '{mission.Id}' route '{route.Id}'";
        var from = RequireReference(sites, route.From, $"{field} origin");
        var to = RequireReference(sites, route.To, $"{field} destination");
        Require(from.Id == "depot" && to.Id == "clinic", $"{field} must connect the depot to the clinic.");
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
