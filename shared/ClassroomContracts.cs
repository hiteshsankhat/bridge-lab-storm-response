#nullable enable

using System;
using System.Text.Json.Serialization;

namespace BridgeLab.Classroom;

public sealed record EnrollmentRequest(string Code, string Alias);
public sealed record Enrollment(Guid MembershipId, string Classroom, string Alias, string Token);
public sealed record Assignment(Guid Id, string Title, string MissionId, string PackId, int PackVersion);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LearningEvent(string Id, long Sequence, string Kind, string? JobRunId = null,
    string? ChallengeId = null, string? Outcome = null, string? MisconceptionId = null)
{
    public const string Started = "attempt_started";
    public const string Completed = "attempt_completed";
    public const string JobOutcome = "job_outcome";
    public const string Misconception = "misconception";

    public static string StableId(string attemptId, long sequence) =>
        FormattableString.Invariant($"{attemptId}-classroom-{sequence}");
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LearningBatch(string AttemptId, Guid AssignmentId, LearningEvent[] Events);
public sealed record LearningReceipt(string[] AcknowledgedIds);
public sealed record SequenceGap(long ExpectedSequence);
