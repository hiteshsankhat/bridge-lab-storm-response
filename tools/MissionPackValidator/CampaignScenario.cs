#nullable enable

using System;
using System.IO;
using System.Linq;

public sealed record CampaignScenario(string Id, CampaignScenarioStep[] Steps, CampaignScenarioResult Expected);

public sealed record CampaignScenarioStep(string Action, string? SiteId = null, int? Quantity = null,
    string? RouteId = null, int? Numerator = null, int? Denominator = null, bool ExpectRejected = false,
    string? DeadEndContains = null);

public sealed record CampaignScenarioResult(int FuelQuarters, int Water, int Blankets, int Trips, bool BonusMet,
    CampaignSiteProgress[] Sites, string[] Outcomes);

public static class CampaignScenarioRunner
{
    public static void Run(CampaignCommandRunner runner, CampaignScenario scenario)
    {
        MissionPackValidator.RequireId(scenario.Id, "scenario ID");
        var path = Path.Combine(Path.GetTempPath(), $"campaign-validator-{Guid.NewGuid():N}.db");
        try
        {
            Run(runner, scenario, new ClinicSaveStore(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void Run(CampaignCommandRunner runner, CampaignScenario scenario, ClinicSaveStore store)
    {
        var checkpoint = StartAttempt(scenario.Id);
        for (int index = 0; index < scenario.Steps.Length; index++)
        {
            var step = scenario.Steps[index] ?? throw Error("expected an action.");
            if (step.Action == "resume")
            {
                var saved = store.LoadLatestInProgress(runner.Reference) ?? throw Error("no matching save.");
                if (!ClinicCommandRunner.Matches(checkpoint, saved))
                {
                    throw Error("the resumed checkpoint differs from the saved attempt.");
                }
                checkpoint = runner.CreateCheckpoint(saved.AttemptId, saved);
                continue;
            }

            if (step.Action == "restart")
            {
                if (checkpoint.Snapshot.Campaign!.DeadEnd is not { } reason ||
                    (step.DeadEndContains is { } name && !reason.Contains(name, StringComparison.Ordinal)))
                {
                    throw Error("expected the named objective to be unreachable.");
                }
                ClinicReplayVerifier.Verify(runner, checkpoint.AttemptId, store.LoadReplay(checkpoint.AttemptId));
                checkpoint = StartAttempt($"{scenario.Id}-restart-{index + 1}");
                continue;
            }

            var kind = step.Action switch
            {
                "allocate_power" => ClinicCommandKind.AllocatePower,
                "assemble_kits" => ClinicCommandKind.AssembleKits,
                "deliver_kits" => ClinicCommandKind.DeliverKits,
                "submit_answer" => ClinicCommandKind.SubmitExact,
                "request_hint" => ClinicCommandKind.RequestHint,
                "confirm_job" => ClinicCommandKind.ConfirmCampaignJob,
                "cancel_job" => ClinicCommandKind.CancelCampaignJob,
                _ => throw Error($"unknown action '{step.Action}'.")
            };
            var command = new ClinicCommand(kind, JobRunId: checkpoint.Snapshot.Campaign!.Question?.JobRunId,
                Numerator: step.Numerator, Denominator: step.Denominator, SiteId: step.SiteId,
                Quantity: step.Quantity, RouteId: step.RouteId);
            var accepted = runner.TryApply(checkpoint, command, out var rejection);
            if (step.ExpectRejected && accepted is null)
            {
                continue;
            }
            if (step.ExpectRejected || accepted is null)
            {
                throw Error(step.ExpectRejected ? "expected a rejection." : rejection ?? "unexpected rejection.");
            }
            if (!store.AppendCommand(checkpoint, command, accepted))
            {
                throw Error("the checkpoint changed while recording the command.");
            }
            checkpoint = accepted.Attempt;

            InvalidDataException Error(string message) => new($"Scenario '{scenario.Id}', step {index + 1}: {message}");
        }

        var progress = checkpoint.Snapshot.Campaign!;
        var expected = scenario.Expected;
        if (!checkpoint.IsComplete || !store.LoadCompletedMissions().Contains((runner.Reference.PackId, runner.Reference.MissionId)) ||
            progress.FuelQuarters != expected.FuelQuarters || progress.Water != expected.Water ||
            progress.Blankets != expected.Blankets || progress.Trips != expected.Trips || progress.BonusMet != expected.BonusMet ||
            !progress.Sites.SequenceEqual(expected.Sites) ||
            !progress.Results.Select(result => result.Outcome).SequenceEqual(expected.Outcomes))
        {
            throw new InvalidDataException($"Scenario '{scenario.Id}' did not finish with the expected objectives, stock and skill outcomes.");
        }

        ClinicReplayVerifier.Verify(runner, checkpoint.AttemptId, store.LoadReplay(checkpoint.AttemptId));

        SavedClinicAttempt StartAttempt(string id)
        {
            var origin = runner.CreateCheckpoint(id);
            if (!store.InitializeAttempt(origin, null))
            {
                throw new InvalidDataException($"Scenario '{scenario.Id}' could not start a recorded attempt.");
            }
            return origin;
        }
    }
}
