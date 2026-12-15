#nullable enable

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

public sealed record ClinicAttemptMetadata(
    int MissionVersion, int RulesVersion, uint Seed,
    string? PackId = null, int? PackVersion = null, string? MissionId = null)
{
    public const int CurrentRulesVersion = 1;

    public static ClinicAttemptMetadata Start(string attemptId, ClinicBoardDefinition board)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(attemptId));
        var seed = BinaryPrimitives.ReadUInt32LittleEndian(hash);
        return new ClinicAttemptMetadata(board.MissionVersion, CurrentRulesVersion, seed,
            board.PackReference.PackId, board.PackReference.PackVersion, board.PackReference.MissionId);
    }
}

public sealed record ClinicChallengeSnapshot(
    CrossingId Crossing,
    int[] SubmittedChoices,
    bool UsedHint,
    bool IsSolved,
    string? JobRunId = null,
    string? ChallengeId = null)
{
    public string Outcome
    {
        get
        {
            if (!IsSolved)
            {
                return "Incomplete";
            }

            return UsedHint || SubmittedChoices.Length > 1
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
    int RequiredCrates = 2);
