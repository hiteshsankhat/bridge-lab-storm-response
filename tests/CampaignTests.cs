using BridgeLab.Classroom;
using Xunit;

namespace BridgeLab.Tests;

public class CampaignTests
{
    internal static readonly string Game = FindGame();

    [Fact]
    public void PublishedFractionsCompareAmountsAndUnits()
    {
        Assert.True(new PackFraction(3, 2, "m").EqualsAmount(new PackFraction(6, 4, "m")));
        Assert.False(new PackFraction(3, 2, "m").EqualsAmount(new PackFraction(6, 4, "L")));
    }

    [Fact]
    public void OfflineOutboxSurvivesFactoryRestartAndAcknowledgesSelectively()
    {
        var folder = Directory.CreateTempSubdirectory("bridge-offline-");
        try
        {
            string path = Path.Combine(folder.FullName, "attempts.db");
            var store = new ClinicSaveStore(path);
            var final = FinishAssignedClinic(store, Guid.NewGuid(), false);
            var restarted = new ClinicSaveStore(path);
            var batch = Assert.Single(restarted.PendingClassroomEvents());
            Assert.Equal(final.AttemptId, batch.AttemptId);
            Assert.Equal(new[] { LearningEvent.Started, LearningEvent.JobOutcome, LearningEvent.Completed },
                batch.Events.Select(item => item.Kind));
            Assert.Equal("Independent", batch.Events[1].Outcome);
            restarted.AcknowledgeClassroomEvents(batch.AttemptId, [batch.Events[0].Id]);
            Assert.Equal(batch.Events[1..], Assert.Single(store.PendingClassroomEvents()).Events);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    internal static SavedClinicAttempt FinishAssignedClinic(ClinicSaveStore store, Guid assignment, bool supported)
    {
        string path = Path.Combine(Game, "Content", "bridge-lab-core", "3.json");
        var pack = MissionPackLoader.Load(File.ReadAllText(path), path, _ => true);
        var board = MissionPackLoader.BuildBoard(pack, "clinic-crossing");
        var attempt = ClinicCommandRunner.CreateCheckpoint(board, Guid.NewGuid().ToString("N"), null);
        attempt = attempt with
        {
            Snapshot = attempt.Snapshot with { Metadata = attempt.Snapshot.Metadata! with { AssignmentId = assignment } }
        };
        Assert.True(store.InitializeAttempt(attempt, null));
        var crossing = CrossingId.Footbridge;
        Apply(new ClinicCommand(ClinicCommandKind.StartRepair, Crossing: crossing));
        string job = attempt.Snapshot.ActiveChallenge!.JobRunId!;
        if (supported)
            Apply(new ClinicCommand(ClinicCommandKind.SubmitChoice, JobRunId: job, OptionId: "six-eighths"));

        Apply(new ClinicCommand(ClinicCommandKind.SubmitChoice, JobRunId: job, OptionId: "six-quarters"));
        Apply(new ClinicCommand(ClinicCommandKind.ConfirmRepair, JobRunId: job));
        Apply(new ClinicCommand(ClinicCommandKind.Deliver, Crossing: crossing, Crates: 1));
        Apply(new ClinicCommand(ClinicCommandKind.Deliver, Crossing: crossing, Crates: 1));
        Assert.True(attempt.IsComplete);
        return attempt;

        void Apply(ClinicCommand command)
        {
            var result = ClinicCommandRunner.TryApply(board, attempt, command, out var rejection);
            Assert.True(result is not null, rejection);
            Assert.True(store.AppendCommand(attempt, command, result));
            attempt = result.Attempt;
        }
    }

    private static string FindGame()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "game");
            if (File.Exists(Path.Combine(path, "project.godot")))
                return path;
        }
        throw new DirectoryNotFoundException("Could not find the Godot project.");
    }
}
