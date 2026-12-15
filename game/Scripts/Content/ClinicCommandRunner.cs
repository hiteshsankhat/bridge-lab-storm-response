#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

[JsonConverter(typeof(JsonStringEnumConverter<ClinicCommandKind>))]
public enum ClinicCommandKind
{
    Unknown,
    StartRepair,
    SubmitChoice,
    SubmitExact,
    RequestHint,
    DecidePractice,
    CancelRepair,
    ConfirmRepair,
    Deliver,
    AllocatePower,
    AssembleKits,
    DeliverKits,
    ConfirmCampaignJob,
    CancelCampaignJob
}

public sealed record ClinicCommand(
    ClinicCommandKind Kind, CrossingId? Crossing = null, string? JobRunId = null,
    string? OptionId = null, int? Numerator = null, int? Denominator = null,
    bool? AcceptPractice = null, int? Crates = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SiteId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RouteId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Quantity = null);

public sealed record ClinicLearningUpdate(
    string Kind, string? JobRunId = null, string? ChallengeId = null,
    ClinicAnswerSubmission? Answer = null, string? Outcome = null,
    bool? RepairCommitted = null, ClinicAttemptMetadata? Metadata = null);

public sealed record ClinicLearningEvent(
    string EventId, long Sequence, long CommandSequence, ClinicLearningUpdate Update)
{
    public static ClinicLearningEvent Create(
        string attemptId, long sequence, long commandSequence, ClinicLearningUpdate update) =>
        new(FormattableString.Invariant($"{attemptId}-event-{sequence}"), sequence, commandSequence, update);

    public static ClinicLearningEvent FromOrigin(SavedClinicAttempt origin) =>
        Create(origin.AttemptId, 1, 0, new("attempt_started", Metadata: origin.Snapshot.Metadata));
}

public sealed record AcceptedClinicCommand(SavedClinicAttempt Attempt, IReadOnlyList<ClinicLearningUpdate> Learning);

public static class ClinicCommandRunner
{
    public static SavedClinicAttempt CreateCheckpoint(
        ClinicBoardDefinition board, string attemptId, SavedClinicAttempt? saved)
    {
        var metadata = (saved?.Snapshot.Metadata ?? ClinicAttemptMetadata.Start(attemptId, board,
            saved is null ? ClinicAttemptMetadata.CurrentRulesVersion : ClinicAttemptMetadata.LegacyRulesVersion)) with
        {
            PackId = board.PackReference.PackId,
            PackVersion = board.PackReference.PackVersion,
            MissionId = board.PackReference.MissionId
        };
        var snapshot = saved?.Snapshot ?? new ClinicMissionState(board).CreateSnapshot();
        var job = snapshot.ActiveChallenge;
        if (job is not null && string.IsNullOrEmpty(job.JobRunId))
        {
            job = job with { JobRunId = $"{attemptId}-legacy-repair" };
        }

        return new SavedClinicAttempt(attemptId, snapshot with
        {
            Metadata = metadata,
            ActiveChallenge = job,
            ClosedJobs = snapshot.ClosedJobs ?? [],
            RequiredCrates = board.RequiredCrates
        }, saved?.RepairOutcome ?? "");
    }

    public static AcceptedClinicCommand? TryApply(
        ClinicBoardDefinition board, SavedClinicAttempt attempt, ClinicCommand command, out string? rejection)
    {
        rejection = null;
        var snapshot = attempt.Snapshot;
        var mission = ClinicMissionState.FromSnapshot(board, snapshot);
        var job = snapshot.ActiveChallenge;
        var history = snapshot.ClosedJobs ?? [];
        var outcome = attempt.RepairOutcome;
        var sequence = checked(snapshot.CommandSequence + 1);
        List<ClinicLearningUpdate> events = [];

        if (mission.IsComplete)
        {
            rejection = "The clinic has already received its required crates.";
            return null;
        }

        if (command.Kind == ClinicCommandKind.StartRepair && command.Crossing is { } crossing && Enum.IsDefined(crossing))
        {
            var runId = FormattableString.Invariant($"{attempt.AttemptId}-job-{sequence}");
            job = mission.TryStartRepairJob(crossing, job, runId, out rejection, startedAtCommand: sequence);
            if (job is null)
            {
                return null;
            }
            events.Add(new("job_started", runId, job.ChallengeId));
        }
        else if (command.Kind == ClinicCommandKind.Deliver && command.Crossing is { } route &&
            Enum.IsDefined(route) && command.Crates is int crates)
        {
            if (job is not null)
            {
                rejection = "Close the repair question before delivering supplies.";
                return null;
            }
            if (!mission.TryDeliver(route, crates))
            {
                rejection = mission.GetDeliveryRejection(route, crates);
                return null;
            }
        }
        else if (job?.JobRunId is { } jobRunId && jobRunId == command.JobRunId)
        {
            if (command.Kind is ClinicCommandKind.CancelRepair or ClinicCommandKind.ConfirmRepair)
            {
                var committed = command.Kind == ClinicCommandKind.ConfirmRepair;
                if (committed && !mission.TryCommitRepair(job))
                {
                    rejection = mission.GetRepairRejection(job.Crossing) ??
                        "Solve this crossing's question before confirming the repair.";
                    return null;
                }

                history = [.. history, new(job, committed)];
                outcome = committed ? job.Outcome : outcome;
                events.Add(new("job_closed", jobRunId, job.ChallengeId, Outcome: job.Outcome, RepairCommitted: committed));
                job = null;
            }
            else
            {
                job = ApplyQuestionCommand(mission, job, command, events);
                if (job is null)
                {
                    return null;
                }
            }
        }
        else
        {
            rejection = "This command does not match the current mission or repair question.";
            return null;
        }

        var next = mission.CreateSnapshot() with
        {
            ActiveChallenge = job,
            ClosedJobs = history,
            CommandSequence = sequence
        };
        return new AcceptedClinicCommand(attempt with { Snapshot = next, RepairOutcome = outcome }, events);
    }

    private static ClinicChallengeSnapshot? ApplyQuestionCommand(
        ClinicMissionState mission, ClinicChallengeSnapshot job, ClinicCommand command, List<ClinicLearningUpdate> events)
    {
        switch (command.Kind)
        {
            case ClinicCommandKind.RequestHint:
                if (mission.RequestHint(job) is { } hinted)
                {
                    events.Add(new("hint_requested", job.JobRunId, mission.GetChallenge(job).Id));
                    return hinted;
                }
                return null;
            case ClinicCommandKind.DecidePractice when command.AcceptPractice is bool accept:
                if (mission.DecidePractice(job, accept) is { } decided)
                {
                    events.Add(new(accept ? "practice_accepted" : "practice_declined", job.JobRunId, job.PendingPracticeId));
                    return decided;
                }
                return null;
            case ClinicCommandKind.SubmitChoice when command.OptionId is { } optionId:
                var options = mission.GetChallenge(job).Answer.Options;
                return RecordAnswer(mission.SubmitAnswer(job, Array.FindIndex(options, option => option.Id == optionId)));
            case ClinicCommandKind.SubmitExact when command.Numerator is int numerator && command.Denominator is int denominator:
                return RecordAnswer(mission.SubmitExactAnswer(job, numerator, denominator));
            default:
                return null;
        }

        ClinicChallengeSnapshot? RecordAnswer(ClinicChallengeSnapshot? next)
        {
            if (next?.Submissions is not { Length: > 0 } submissions)
            {
                return null;
            }

            var answer = submissions[^1];
            events.Add(new("answer_submitted", job.JobRunId, answer.ChallengeId, Answer: answer));
            if (next.PendingPracticeId is { } practiceId)
            {
                events.Add(new("practice_offered", job.JobRunId, practiceId));
            }
            if (job.Phase == ClinicQuestionPhase.Practice && next.Phase == ClinicQuestionPhase.Retry)
            {
                events.Add(new("practice_completed", job.JobRunId, answer.ChallengeId));
            }
            return next;
        }
    }

    public static bool Matches<T>(T expected, T actual) =>
        JsonNode.DeepEquals(JsonSerializer.SerializeToNode(expected), JsonSerializer.SerializeToNode(actual));
}
