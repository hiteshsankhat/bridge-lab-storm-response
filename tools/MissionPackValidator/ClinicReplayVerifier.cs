#nullable enable

using System.IO;

public static class ClinicReplayVerifier
{
    private delegate AcceptedClinicCommand? ApplyCommand(SavedClinicAttempt attempt, ClinicCommand command,
        out string? rejection);

    public static ClinicReplayLog Run(string gameDirectory, string databasePath, string attemptId,
        string? localContent = null)
    {
        var log = new ClinicSaveStore(databasePath).LoadReplay(attemptId);
        var metadata = log.Origin.Snapshot.Metadata;
        if (metadata is not { PackId: not null, PackVersion: not null, MissionId: not null })
        {
            throw new InvalidDataException($"Attempt '{attemptId}' has no pinned mission pack.");
        }

        string ResourcePath(string resource) => Path.Combine(gameDirectory, resource[6..]);
        string ReadPack(string resource)
        {
            if (localContent is not null)
            {
                var path = Path.Combine(localContent, resource["res://Content/".Length..]);
                if (File.Exists(path))
                {
                    return File.ReadAllText(path);
                }
            }
            return File.ReadAllText(ResourcePath(resource));
        }
        var (pack, mission) = MissionPackLoader.ResolveMission(MissionPackLoader.ReadSavedReference(metadata),
            ReadPack, resource => File.Exists(ResourcePath(resource)),
            metadata.MissionVersion);
        if (mission.UsesCampaignRules)
        {
            Verify(new CampaignCommandRunner(pack, mission), attemptId, log);
        }
        else
        {
            Verify(MissionPackLoader.BuildBoard(pack, mission.Id), attemptId, log);
        }
        return log;
    }

    public static void Verify(CampaignCommandRunner runner, string attemptId, ClinicReplayLog log)
    {
        if (!ClinicCommandRunner.Matches(runner.CreateCheckpoint(attemptId), log.Origin))
        {
            throw new InvalidDataException($"Attempt '{attemptId}' has an invalid campaign starting checkpoint.");
        }
        VerifyLog(log, runner.TryApply);
    }

    public static void Verify(ClinicBoardDefinition board, string attemptId, ClinicReplayLog log)
    {
        var current = log.Origin;
        if (current.AttemptId != attemptId || current.Snapshot.CommandSequence != 0 ||
            current.Snapshot.Metadata is not { } metadata || !ClinicAttemptMetadata.SupportsRules(metadata.RulesVersion) ||
            metadata.PackId != board.PackReference.PackId || metadata.PackVersion != board.PackReference.PackVersion ||
            metadata.MissionId != board.PackReference.MissionId || metadata.MissionVersion != board.MissionVersion ||
            current.Snapshot.RequiredCrates != board.RequiredCrates)
        {
            throw new InvalidDataException($"Attempt '{attemptId}' has an invalid replay starting checkpoint.");
        }
        if (current.Snapshot.ActiveChallenge is { } activeChallenge)
        {
            ClinicMissionState.FromSnapshot(board, current.Snapshot).GetChallenge(activeChallenge);
        }

        VerifyLog(log, (SavedClinicAttempt attempt, ClinicCommand command, out string? rejection) =>
            ClinicCommandRunner.TryApply(board, attempt, command, out rejection));
    }

    private static void VerifyLog(ClinicReplayLog log, ApplyCommand apply)
    {
        var current = log.Origin;
        string attemptId = current.AttemptId;
        int eventIndex = 0;
        VerifyEvent(ClinicLearningEvent.FromOrigin(current));
        foreach (var entry in log.Commands)
        {
            long expectedSequence = current.Snapshot.CommandSequence + 1;
            if (entry.Sequence != expectedSequence)
            {
                throw new InvalidDataException($"Expected command {expectedSequence}, found {entry.Sequence}.");
            }

            var accepted = apply(current, entry.Command, out var rejection)
                ?? throw new InvalidDataException($"Replay rejected command {entry.Sequence} ({entry.Command.Kind}). {rejection}");
            if (!ClinicCommandRunner.Matches(entry.Checkpoint, accepted.Attempt))
            {
                throw new InvalidDataException($"Logical state diverged at command {entry.Sequence} ({entry.Command.Kind}).");
            }

            foreach (var update in accepted.Learning)
            {
                VerifyEvent(ClinicLearningEvent.Create(attemptId, eventIndex + 1L, entry.Sequence, update));
            }
            current = accepted.Attempt;
        }

        if (eventIndex != log.LearningEvents.Count)
        {
            throw new InvalidDataException($"Unexpected learning event at sequence {eventIndex + 1}.");
        }
        if (!ClinicCommandRunner.Matches(log.Latest, current))
        {
            throw new InvalidDataException($"Logical state after command {current.Snapshot.CommandSequence} differs from the latest save.");
        }

        void VerifyEvent(ClinicLearningEvent expected)
        {
            if (eventIndex >= log.LearningEvents.Count || log.LearningEvents[eventIndex] != expected)
            {
                throw new InvalidDataException(
                    $"Learning event {expected.Sequence} diverged at command {expected.CommandSequence} ({expected.Update.Kind}).");
            }
            eventIndex++;
        }
    }
}
