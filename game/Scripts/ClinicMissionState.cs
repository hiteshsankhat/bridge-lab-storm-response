#nullable enable
using System;
using System.Collections.Generic;

public enum CrossingId
{
    Footbridge,
    CartCrossing
}

public sealed class ClinicMissionState
{
    public ClinicBoardDefinition Board { get; }
    public int RequiredCrates => Board.RequiredCrates;
    public int DepotCrates { get; private set; }
    public int ClinicCrates { get; private set; }
    public int DeliveryTrips { get; private set; }
    public bool IsComplete => ClinicCrates >= RequiredCrates;

    private readonly HashSet<CrossingId> _openCrossings = new();

    public TimberLength Timber { get; private set; }
    public int TimberQuarters => Timber.Quarters;

    public ClinicMissionState(ClinicBoardDefinition board)
    {
        Board = board;
        Timber = board.StartingTimber;
        DepotCrates = board.StartingDepotCrates;
        ClinicCrates = board.StartingClinicCrates;
        foreach (var route in board.Routes)
        {
            if (route.InitiallyOpen)
            {
                _openCrossings.Add(route.Id);
            }
        }
    }

    public bool IsObjectiveMet(string objectiveId) => ClinicCrates >= Board.GetObjectiveTarget(objectiveId);

    public bool CanCarryCargo(
        CrossingId crossing, ClinicSiteId from, ClinicSiteId to, int crates) =>
        GetCargoRejection(crossing, from, to, crates) is null;

    private string? GetCargoRejection(
        CrossingId crossing, ClinicSiteId from, ClinicSiteId to, int crates)
    {
        if (!IsOpen(crossing))
        {
            return "Repair this crossing before delivering supplies.";
        }

        var route = GetCrossing(crossing);
        if (route.From != from || route.To != to)
        {
            return "This route does not connect the selected sites.";
        }

        if (crates <= 0)
        {
            return "Choose at least one crate.";
        }

        var unit = route.Capacity == 1 ? "crate" : "crates";
        return crates > route.Capacity
            ? $"This crossing carries at most {route.Capacity} {unit} per trip."
            : null;
    }

    public CrossingId? FindOpenRoute(ClinicSiteId from, ClinicSiteId to, int crates)
    {
        foreach (var route in Board.Routes)
        {
            if (CanCarryCargo(route.Id, from, to, crates))
            {
                return route.Id;
            }
        }

        return null;
    }

    public int GetDeliveryAmount(CrossingId crossing)
    {
        if (!CanCarryCargo(crossing, ClinicSiteId.Depot, ClinicSiteId.Clinic, 1))
        {
            return 0;
        }

        var routeCapacity = GetCrossing(crossing).Capacity;
        var remaining = Math.Max(0, RequiredCrates - ClinicCrates);
        return Math.Min(routeCapacity, Math.Min(DepotCrates, remaining));
    }

    public bool TryDeliver(CrossingId crossing) =>
        TryDeliver(crossing, GetDeliveryAmount(crossing));

    public string? GetDeliveryRejection(CrossingId crossing, int crates)
    {
        if (IsComplete)
        {
            return "The clinic has already received its required crates.";
        }

        if (DepotCrates == 0)
        {
            return "The depot has no crates left.";
        }

        var rejection = GetCargoRejection(
            crossing, ClinicSiteId.Depot, ClinicSiteId.Clinic, crates);
        if (rejection is not null)
        {
            return rejection;
        }

        if (crates > DepotCrates)
        {
            return "The depot has fewer crates than this delivery requires.";
        }

        return crates > RequiredCrates - ClinicCrates
            ? "The clinic needs fewer crates than this delivery would send."
            : null;
    }

    public bool TryDeliver(CrossingId crossing, int crates)
    {
        if (GetDeliveryRejection(crossing, crates) is not null)
        {
            return false;
        }

        DepotCrates -= crates;
        ClinicCrates += crates;
        DeliveryTrips++;
        return true;
    }

    public ClinicRouteDefinition GetCrossing(CrossingId crossing) => Board.GetRoute(crossing);

    public bool IsOpen(CrossingId crossing) => _openCrossings.Contains(crossing);

    public string? GetRepairRejection(CrossingId crossing)
    {
        if (IsOpen(crossing))
        {
            return "This crossing is already repaired.";
        }

        var route = GetCrossing(crossing);
        foreach (var prerequisite in route.RepairPrerequisites)
        {
            if (!IsOpen(prerequisite))
            {
                return $"Repair {GetCrossing(prerequisite).Name} first.";
            }
        }

        return TimberQuarters < route.RepairCost.Quarters
            ? "There is not enough timber to repair this crossing."
            : null;
    }

    public bool CanRepair(CrossingId crossing) =>
        GetRepairRejection(crossing) is null;

    public ClinicChallengeSnapshot? TryStartRepairJob(
        CrossingId crossing,
        ClinicChallengeSnapshot? activeJob,
        string jobRunId,
        out string? rejection)
    {
        rejection = activeJob is not null
            ? "Finish or cancel the current repair question first."
            : GetRepairRejection(crossing);

        if (rejection is not null)
        {
            return null;
        }

        return new ClinicChallengeSnapshot(
            crossing, [], UsedHint: false, IsSolved: false, JobRunId: jobRunId,
            ChallengeId: GetCrossing(crossing).Challenge.Id);
    }

    public PackChallenge GetChallenge(ClinicChallengeSnapshot job)
    {
        var challenge = GetCrossing(job.Crossing).Challenge;
        if (job.ChallengeId is not null && job.ChallengeId != challenge.Id)
        {
            throw new System.IO.InvalidDataException("The saved question does not match this mission pack.");
        }
        return challenge;
    }

    public ClinicChallengeSnapshot? SubmitAnswer(ClinicChallengeSnapshot job, int choice)
    {
        var challenge = GetChallenge(job);
        if (job.IsSolved || choice < 0 || choice >= challenge.Answer.Options.Length)
        {
            return null;
        }

        return job with
        {
            SubmittedChoices = [.. job.SubmittedChoices, choice],
            IsSolved = choice == challenge.Answer.CorrectIndex
        };
    }

    public ClinicChallengeSnapshot? RequestHint(ClinicChallengeSnapshot job) =>
        job.IsSolved || job.UsedHint || string.IsNullOrWhiteSpace(GetChallenge(job).Hint)
            ? null : job with { UsedHint = true };

    public bool TryCommitRepair(ClinicChallengeSnapshot job) =>
        job.IsSolved && job.SubmittedChoices.Length > 0 &&
        job.SubmittedChoices[^1] == GetChallenge(job).Answer.CorrectIndex && TryRepair(job.Crossing);

    public bool TryRepair(CrossingId crossing)
    {
        if (!CanRepair(crossing))
        {
            return false;
        }

        Timber = new TimberLength(TimberQuarters - GetCrossing(crossing).RepairCost.Quarters);
        _openCrossings.Add(crossing);
        return true;
    }

    public ClinicMissionSnapshot CreateSnapshot() => new(
        TimberQuarters,
        DepotCrates,
        ClinicCrates,
        DeliveryTrips,
        IsOpen(CrossingId.Footbridge),
        IsOpen(CrossingId.CartCrossing),
        RequiredCrates: RequiredCrates);

    public static ClinicMissionState FromSnapshot(ClinicBoardDefinition board, ClinicMissionSnapshot snapshot)
    {
        var mission = new ClinicMissionState(board)
        {
            Timber = new TimberLength(snapshot.TimberQuarters),
            DepotCrates = snapshot.DepotCrates,
            ClinicCrates = snapshot.ClinicCrates,
            DeliveryTrips = snapshot.DeliveryTrips
        };

        mission._openCrossings.Clear();
        if (snapshot.FootbridgeOpen)
        {
            mission._openCrossings.Add(CrossingId.Footbridge);
        }

        if (snapshot.CartCrossingOpen)
        {
            mission._openCrossings.Add(CrossingId.CartCrossing);
        }

        return mission;
    }
}
