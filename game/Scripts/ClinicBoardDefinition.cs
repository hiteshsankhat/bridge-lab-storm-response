#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

public enum ClinicSiteId
{
    Depot,
    Clinic
}

public readonly record struct ClinicCell(int X, int Y);

public sealed record ClinicSiteDefinition(
    ClinicSiteId Id, ClinicCell Cell, char Marker);

public sealed record ClinicRouteDefinition(
    CrossingId Id,
    string ContentId,
    string Name,
    ClinicSiteId From,
    ClinicSiteId To,
    TimberLength RepairCost,
    int Capacity,
    ClinicCell CrossingCell,
    char Marker,
    IReadOnlyList<ClinicCell> Cells,
    bool InitiallyOpen,
    string JobId,
    IReadOnlyList<CrossingId> RepairPrerequisites,
    PackChallenge Challenge);

public sealed class ClinicBoardDefinition
{
    private readonly string[] _tiles;
    private readonly Dictionary<CrossingId, ClinicRouteDefinition> _routes;
    private readonly Dictionary<string, int> _objectiveTargets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PackSkill> _skills;
    private readonly PackChallenge[] _challenges;

    public MissionPackReference PackReference { get; }
    public int MissionVersion { get; }
    public string Title { get; }
    public string Briefing { get; }
    public int Width { get; }
    public int Height { get; }
    public ClinicSiteDefinition Depot { get; }
    public ClinicSiteDefinition Clinic { get; }
    public IReadOnlyList<ClinicRouteDefinition> Routes { get; }
    public IReadOnlyList<string> RequiredObjectives { get; }
    public int RequiredCrates { get; }
    public TimberLength StartingTimber { get; }
    public int StartingDepotCrates { get; }
    public int StartingClinicCrates { get; }

    internal ClinicBoardDefinition(MissionPack pack, PackMission mission)
    {
        PackReference = new MissionPackReference(pack.Id, pack.Version, mission.Id);
        MissionVersion = mission.Version;
        Title = mission.Title;
        Briefing = mission.Briefing;
        Width = mission.Width;
        Height = mission.Height;
        _tiles = (string[])mission.Tiles.Clone();
        var sites = mission.Sites.ToDictionary(site => site.Id);
        Depot = new ClinicSiteDefinition(ClinicSiteId.Depot, sites["depot"].Position, 'D');
        Clinic = new ClinicSiteDefinition(ClinicSiteId.Clinic, sites["clinic"].Position, 'C');

        var jobs = mission.Jobs.ToDictionary(job => job.Id);
        var jobsByRoute = mission.Jobs.ToDictionary(job => job.RouteId);
        var challenges = pack.Challenges.ToDictionary(challenge => challenge.Id);
        _skills = pack.Skills.ToDictionary(skill => skill.Id);
        _challenges = pack.Challenges.OrderBy(challenge => challenge.Id, StringComparer.Ordinal).ToArray();
        var routes = Array.ConvertAll(mission.Routes, route =>
        {
            var id = ToCrossingId(route.Id);
            var job = jobsByRoute[route.Id];
            return new ClinicRouteDefinition(
                id, route.Id, route.Name, Depot.Id, Clinic.Id,
                job.RepairCost.ToTimber(), route.Capacity, route.CrossingCell,
                id == CrossingId.Footbridge ? 'F' : 'K',
                Array.AsReadOnly((ClinicCell[])route.Cells.Clone()), route.InitialStatus == "open",
                job.Id, Array.AsReadOnly(Array.ConvertAll(job.PrerequisiteIds, prerequisite =>
                    ToCrossingId(jobs[prerequisite].RouteId))),
                challenges[job.ChallengeId]);
        });
        Routes = Array.AsReadOnly(routes);
        _routes = routes.ToDictionary(route => route.Id);

        var objectives = mission.Objectives.ToDictionary(objective => objective.Id);
        foreach (var objective in mission.Objectives)
        {
            TargetIncludingPrerequisites(objective.Id);
        }
        RequiredObjectives = Array.AsReadOnly(mission.Objectives.Where(objective => objective.Required)
            .Select(objective => objective.Id).ToArray());
        RequiredCrates = RequiredObjectives.Max(GetObjectiveTarget);
        var stock = mission.InitialStock ?? throw new InvalidDataException("Clinic Crossing requires starting stock.");
        StartingTimber = stock.Timber.ToTimber();
        StartingDepotCrates = stock.DepotCrates;
        StartingClinicCrates = stock.ClinicCrates;

        // All supported objectives are clinic crate thresholds. Their prerequisite chain raises the
        // effective threshold to the largest value on that chain.
        int TargetIncludingPrerequisites(string id)
        {
            if (_objectiveTargets.TryGetValue(id, out int existing))
            {
                return existing;
            }

            var objective = objectives[id];
            int target = objective.Crates;
            foreach (var prerequisite in objective.PrerequisiteIds)
            {
                target = Math.Max(target, TargetIncludingPrerequisites(prerequisite));
            }
            return _objectiveTargets[id] = target;
        }
    }

    internal PackChallenge ChooseOpeningQuestion(CrossingId crossing, ClinicAttemptMetadata? metadata, long sequence) =>
        GetRoute(crossing).Challenge.ChooseOpeningVariant(id => _challenges.Single(question => question.Id == id), metadata, sequence);

    internal PackChallenge? FindPrerequisiteQuestion(
        PackChallenge original, ClinicAttemptMetadata? metadata, long startedAtCommand) =>
        ChooseChallenge(challenge => challenge.PracticeOnly &&
            _skills[original.SkillId].PrerequisiteIds.Contains(challenge.SkillId), metadata, startedAtCommand, "practice");

    internal PackChallenge FindRetryQuestion(
        PackChallenge original, ClinicAttemptMetadata? metadata, long startedAtCommand) =>
        original.VariantGroupId is null
            ? original
            : ChooseChallenge(challenge => challenge.Id != original.Id &&
                challenge.VariantGroupId == original.VariantGroupId, metadata, startedAtCommand, "retry") ?? original;

    private PackChallenge? ChooseChallenge(
        Predicate<PackChallenge> eligible, ClinicAttemptMetadata? metadata, long startedAtCommand, string phase)
    {
        if (metadata is null || metadata.RulesVersion == ClinicAttemptMetadata.LegacyRulesVersion)
        {
            return Array.Find(_challenges, eligible);
        }

        // _challenges is sorted by ID so pack definition order cannot change the selected question.
        var candidates = Array.FindAll(_challenges, eligible);
        if (candidates.Length == 0)
        {
            return null;
        }

        var key = FormattableString.Invariant($"{metadata.Seed}:{startedAtCommand}:{phase}");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        var index = BinaryPrimitives.ReadUInt32LittleEndian(hash) % (uint)candidates.Length;
        return candidates[index];
    }

    private static CrossingId ToCrossingId(string id) => id switch
    {
        "footbridge" => CrossingId.Footbridge,
        "cart-crossing" => CrossingId.CartCrossing,
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public ClinicRouteDefinition GetRoute(CrossingId id) => _routes[id];

    public int GetObjectiveTarget(string id) => _objectiveTargets[id];

    internal IReadOnlyList<string> Terrain => Array.AsReadOnly(_tiles);

    public string[] BuildRows()
    {
        var grid = Array.ConvertAll(_tiles, row => row.ToCharArray());
        foreach (var route in Routes)
        {
            foreach (var cell in route.Cells)
            {
                grid[cell.Y][cell.X] = 'o';
            }
        }

        foreach (var route in Routes)
        {
            var crossing = route.CrossingCell;
            grid[crossing.Y][crossing.X] = route.Marker;
        }

        grid[Depot.Cell.Y][Depot.Cell.X] = Depot.Marker;
        grid[Clinic.Cell.Y][Clinic.Cell.X] = Clinic.Marker;
        return Array.ConvertAll(grid, row => new string(row));
    }
}
