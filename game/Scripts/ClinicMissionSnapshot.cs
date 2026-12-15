#nullable enable

using System;
using System.Buffers.Binary;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

public sealed record ClinicAttemptMetadata(
    int MissionVersion, int RulesVersion, uint Seed,
    string? PackId = null, int? PackVersion = null, string? MissionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AssignmentId = null)
{
    public const int LegacyRulesVersion = 1;
    public const int CurrentRulesVersion = 2;

    public static bool SupportsRules(int version) => version is LegacyRulesVersion or CurrentRulesVersion;

    public static ClinicAttemptMetadata Start(
        string attemptId, ClinicBoardDefinition board, int rulesVersion = CurrentRulesVersion) =>
        Start(attemptId, board.PackReference, board.MissionVersion, rulesVersion);

    public static ClinicAttemptMetadata Start(string attemptId, MissionPackReference reference,
        int missionVersion, int rulesVersion = CurrentRulesVersion)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(attemptId));
        var seed = BinaryPrimitives.ReadUInt32LittleEndian(hash);
        return new ClinicAttemptMetadata(missionVersion, rulesVersion, seed,
            reference.PackId, reference.PackVersion, reference.MissionId);
    }
}

public enum ClinicQuestionPhase
{
    Main,
    Practice,
    Retry
}

public sealed record ClinicAnswerSubmission(
    string ChallengeId, ClinicQuestionPhase Phase, bool IsCorrect,
    string? OptionId = null, int? Numerator = null, int? Denominator = null,
    string? MisconceptionId = null);

public sealed record ClinicChallengeSnapshot(
    CrossingId Crossing,
    int[] SubmittedChoices,
    bool UsedHint,
    bool IsSolved,
    string? JobRunId = null,
    string? ChallengeId = null,
    ClinicQuestionPhase Phase = ClinicQuestionPhase.Main,
    string? PendingPracticeId = null,
    bool PracticeOffered = false,
    bool? CurrentHintVisible = null,
    ClinicAnswerSubmission[]? Submissions = null,
    long StartedAtCommand = 0)
{
    [JsonIgnore]
    public bool HintIsVisible => CurrentHintVisible ?? UsedHint;

    public string Outcome
    {
        get
        {
            if (!IsSolved)
            {
                return "Incomplete";
            }

            bool neededSupport = Submissions is { } submissions
                ? submissions.Any(submission => !submission.IsCorrect || submission.Phase == ClinicQuestionPhase.Practice)
                : SubmittedChoices.Length > 1;

            return UsedHint || neededSupport
                ? "Supported"
                : "Independent";
        }
    }
}

public sealed record ClosedClinicJob(
    ClinicChallengeSnapshot Job,
    bool RepairCommitted);

public sealed record ClinicMissionSnapshot(
    int TimberQuarters,
    int DepotCrates,
    int ClinicCrates,
    int DeliveryTrips,
    bool FootbridgeOpen,
    bool CartCrossingOpen,
    ClinicChallengeSnapshot? ActiveChallenge = null,
    ClinicAttemptMetadata? Metadata = null,
    ClosedClinicJob[]? ClosedJobs = null,
    int RequiredCrates = 2,
    long CommandSequence = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignProgress? Campaign = null);
