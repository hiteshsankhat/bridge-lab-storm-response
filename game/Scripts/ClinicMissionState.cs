#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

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
    private readonly ClinicAttemptMetadata? _metadata;

    public TimberLength Timber { get; private set; }
    public int TimberQuarters => Timber.Quarters;

    public ClinicMissionState(ClinicBoardDefinition board, ClinicAttemptMetadata? metadata = null)
    {
        Board = board;
        _metadata = metadata;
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

    public string? GetDeadEndReason()
    {
        int missing = RequiredCrates - ClinicCrates;
        if (missing <= 0)
        {
            return null;
        }
        if (DepotCrates < missing)
        {
            return $"Deliver {RequiredCrates} crates to the clinic: {missing} still needed, and the depot has {DepotCrates}.";
        }
        if (FindOpenRoute(ClinicSiteId.Depot, ClinicSiteId.Clinic, 1) is not null ||
            Board.Routes.Any(route => GetRequiredTimber(route.Id, new HashSet<CrossingId>()) <= TimberQuarters))
        {
            return null;
        }
        return $"Deliver {RequiredCrates} crates to the clinic: no route is open and there is too little timber to open one.";
    }

    private long GetRequiredTimber(CrossingId crossing, HashSet<CrossingId> included)
    {
        if (IsOpen(crossing) || !included.Add(crossing))
        {
            return 0;
        }
        var route = GetCrossing(crossing);
        return route.RepairCost.Quarters + route.RepairPrerequisites.Sum(id => GetRequiredTimber(id, included));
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
        out string? rejection,
        long startedAtCommand = 0)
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
            ChallengeId: Board.ChooseOpeningQuestion(crossing, _metadata, startedAtCommand).Id, CurrentHintVisible: false,
            Submissions: [], StartedAtCommand: startedAtCommand);
    }

    public PackChallenge GetChallenge(ClinicChallengeSnapshot job)
    {
        var original = GetCrossing(job.Crossing).Challenge;
        var challenge = job.Phase switch
        {
            ClinicQuestionPhase.Main => Board.ChooseOpeningQuestion(job.Crossing, _metadata, job.StartedAtCommand),
            ClinicQuestionPhase.Practice => Board.FindPrerequisiteQuestion(original, _metadata, job.StartedAtCommand),
            ClinicQuestionPhase.Retry => Board.FindRetryQuestion(original, _metadata, job.StartedAtCommand),
            _ => null
        };
        if (challenge is null || (job.ChallengeId ?? original.Id) != challenge.Id)
        {
            throw new InvalidDataException("The saved question does not match this mission pack.");
        }
        return challenge;
    }

    public ClinicChallengeSnapshot? SubmitAnswer(ClinicChallengeSnapshot job, int choice)
    {
        var challenge = GetChallenge(job);
        if (!CanSubmit(job) || challenge.Answer.Type != PackAnswer.MultipleChoice ||
            choice < 0 || choice >= challenge.Answer.Options.Length)
        {
            return null;
        }

        var option = challenge.Answer.Options[choice];
        return RecordAnswer(job, challenge, new ClinicAnswerSubmission(challenge.Id, job.Phase,
            choice == challenge.Answer.CorrectIndex, OptionId: option.Id, MisconceptionId: option.MisconceptionId));
    }

    public ClinicChallengeSnapshot? SubmitExactAnswer(ClinicChallengeSnapshot job, int numerator, int denominator)
    {
        var challenge = GetChallenge(job);
        if (!CanSubmit(job) || challenge.Answer.Type != PackAnswer.ExactFraction || denominator == 0)
        {
            return null;
        }

        return RecordAnswer(job, challenge, new ClinicAnswerSubmission(challenge.Id, job.Phase,
            challenge.Answer.MatchesFraction(numerator, denominator), Numerator: numerator, Denominator: denominator));
    }

    public ClinicChallengeSnapshot? DecidePractice(ClinicChallengeSnapshot job, bool accept)
    {
        if (job.IsSolved || job.Phase != ClinicQuestionPhase.Main || job.PendingPracticeId is null)
        {
            return null;
        }

        var practice = Board.FindPrerequisiteQuestion(GetChallenge(job), _metadata, job.StartedAtCommand);
        if (practice?.Id != job.PendingPracticeId)
        {
            return null;
        }

        return accept
            ? job with { Phase = ClinicQuestionPhase.Practice, ChallengeId = practice.Id,
                PendingPracticeId = null, CurrentHintVisible = false }
            : job with { PendingPracticeId = null };
    }

    public string GetQuestionFeedback(ClinicChallengeSnapshot job)
    {
        var challenge = GetChallenge(job);
        var last = GetSubmissions(job).LastOrDefault(submission =>
            submission.ChallengeId == challenge.Id && submission.Phase == job.Phase);
        if (last is null)
        {
            return job.Phase == ClinicQuestionPhase.Retry ? "Practice complete. Try the repair question again." : "";
        }

        if (last.IsCorrect)
        {
            return challenge.SuccessFeedback;
        }

        return challenge.Answer.Options.FirstOrDefault(option => option.Id == last.OptionId)?.Feedback
            ?? challenge.RetryFeedback;
    }

    public ClinicChallengeSnapshot? RequestHint(ClinicChallengeSnapshot job) =>
        !CanSubmit(job) || job.HintIsVisible || string.IsNullOrWhiteSpace(GetChallenge(job).Hint)
            ? null : job with { UsedHint = true, CurrentHintVisible = true };

    public bool TryCommitRepair(ClinicChallengeSnapshot job)
    {
        if (!job.IsSolved || job.Phase == ClinicQuestionPhase.Practice || job.PendingPracticeId is not null ||
            GetSubmissions(job).LastOrDefault() is not { IsCorrect: true } final)
        {
            return false;
        }

        var challenge = GetChallenge(job);
        if (final.ChallengeId != challenge.Id || final.Phase != job.Phase)
        {
            return false;
        }

        var answer = challenge.Answer;
        var matches = answer.Type == PackAnswer.MultipleChoice
            ? final.OptionId is not null && final.OptionId == answer.CorrectOptionId
            : final.Numerator is int numerator && final.Denominator is int denominator &&
              answer.MatchesFraction(numerator, denominator);
        return matches && TryRepair(job.Crossing);
    }

    private static bool CanSubmit(ClinicChallengeSnapshot job) => !job.IsSolved && job.PendingPracticeId is null;

    private ClinicAnswerSubmission[] GetSubmissions(ClinicChallengeSnapshot job)
    {
        if (job.Submissions is { } submissions)
        {
            return submissions;
        }

        var original = GetCrossing(job.Crossing).Challenge;
        return Array.ConvertAll(job.SubmittedChoices, choice =>
        {
            if (choice < 0 || choice >= original.Answer.Options.Length)
            {
                throw new InvalidDataException("A saved answer choice does not match this mission pack.");
            }

            var option = original.Answer.Options[choice];
            return new ClinicAnswerSubmission(original.Id, ClinicQuestionPhase.Main,
                choice == original.Answer.CorrectIndex, OptionId: option.Id, MisconceptionId: option.MisconceptionId);
        });
    }

    private ClinicChallengeSnapshot RecordAnswer(
        ClinicChallengeSnapshot job, PackChallenge challenge, ClinicAnswerSubmission submission)
    {
        ClinicAnswerSubmission[] history = [.. GetSubmissions(job), submission];
        var next = job with { Submissions = history };
        if (job.Phase == ClinicQuestionPhase.Practice)
        {
            if (!submission.IsCorrect)
            {
                return next;
            }

            var retry = Board.FindRetryQuestion(GetCrossing(job.Crossing).Challenge, _metadata, job.StartedAtCommand);
            return next with { Phase = ClinicQuestionPhase.Retry, ChallengeId = retry.Id,
                CurrentHintVisible = false };
        }

        if (submission.IsCorrect)
        {
            return next with { IsSolved = true };
        }

        if (job.Phase == ClinicQuestionPhase.Main && !job.PracticeOffered &&
            history.Count(answer => answer.Phase == ClinicQuestionPhase.Main && !answer.IsCorrect) == 2 &&
            Board.FindPrerequisiteQuestion(challenge, _metadata, job.StartedAtCommand) is { } practice)
        {
            return next with { PendingPracticeId = practice.Id, PracticeOffered = true };
        }

        return next;
    }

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
        Metadata: _metadata, RequiredCrates: RequiredCrates);

    public static ClinicMissionState FromSnapshot(ClinicBoardDefinition board, ClinicMissionSnapshot snapshot)
    {
        var mission = new ClinicMissionState(board, snapshot.Metadata)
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
