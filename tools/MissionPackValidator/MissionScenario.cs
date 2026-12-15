#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed record MissionScenario(
    string Id, string MissionId, MissionScenarioStep[] Steps, MissionScenarioResult Expected);

public sealed record MissionScenarioStep(
    string Action, string? JobId = null, string? ChoiceId = null,
    string? RouteId = null, int? Crates = null,
    int? Numerator = null, int? Denominator = null, bool ExpectRejected = false,
    MissionScenarioQuestion? Question = null, MissionScenarioFraction[]? Fractions = null);

public sealed record MissionScenarioQuestion(
    string ChallengeId, string Phase, string Outcome, int SubmissionCount,
    string? PendingPracticeId = null, bool HintVisible = false, string? LastMisconception = null);

public sealed record MissionScenarioFraction(int Numerator, int Denominator);

public sealed record MissionScenarioResult(
    int TimberQuarters, int DepotCrates, int ClinicCrates, int DeliveryTrips, string[] OpenRouteIds);

public static class MissionScenarioRunner
{
    public static ClinicMissionState Run(ClinicBoardDefinition board, MissionScenario scenario)
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"clinic-validator-{Guid.NewGuid():N}.db");
        try
        {
            return Run(board, scenario, new ClinicSaveStore(databasePath));
        }
        finally
        {
            File.Delete(databasePath);
        }
    }

    private static ClinicMissionState Run(ClinicBoardDefinition board, MissionScenario scenario, ClinicSaveStore store)
    {
        MissionPackValidator.RequireId(scenario.Id, "scenario ID");
        if (scenario.MissionId != board.PackReference.MissionId)
        {
            throw new InvalidDataException($"Scenario '{scenario.Id}' does not belong to this mission.");
        }

        var checkpoint = ClinicCommandRunner.CreateCheckpoint(board, scenario.Id, saved: null);
        if (!store.InitializeAttempt(checkpoint, previousSave: null))
        {
            throw new InvalidDataException($"Scenario '{scenario.Id}' could not start a recorded attempt.");
        }

        var state = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
        var activeJob = checkpoint.Snapshot.ActiveChallenge;
        string? jobRunId = null;
        for (int index = 0; index < scenario.Steps.Length; index++)
        {
            var step = scenario.Steps[index];
            if (step is null)
            {
                throw StepError(index, "expected an action.");
            }

            switch (step.Action)
            {
                case "start_repair":
                {
                    var route = board.Routes.SingleOrDefault(route => route.JobId == step.JobId)
                        ?? throw StepError(index, $"unknown repair job '{step.JobId}'.");
                    Apply(index, new(ClinicCommandKind.StartRepair, Crossing: route.Id));
                    jobRunId = activeJob?.JobRunId;
                    break;
                }
                case "submit_answer":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    if (step is { ChoiceId: { } choiceId, Numerator: null, Denominator: null })
                    {
                        Apply(index, new(ClinicCommandKind.SubmitChoice, JobRunId: job.JobRunId, OptionId: choiceId));
                    }
                    else if (step is { ChoiceId: null, Numerator: int numerator, Denominator: int denominator })
                    {
                        Apply(index, new(ClinicCommandKind.SubmitExact, JobRunId: job.JobRunId,
                            Numerator: numerator, Denominator: denominator));
                    }
                    else
                    {
                        throw StepError(index, "supply one choice ID or a numerator and denominator.");
                    }

                    break;
                }
                case "accept_practice":
                case "decline_practice":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    Apply(index, new(ClinicCommandKind.DecidePractice, JobRunId: job.JobRunId,
                        AcceptPractice: step.Action == "accept_practice"));
                    break;
                }
                case "assert_question":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    var expectedQuestion = step.Question ?? throw StepError(index, "missing question expectations.");
                    var actualQuestion = new MissionScenarioQuestion(
                        state.GetChallenge(job).Id, job.Phase.ToString(), job.Outcome,
                        job.Submissions?.Length ?? job.SubmittedChoices.Length,
                        job.PendingPracticeId, job.HintIsVisible, job.Submissions?.LastOrDefault()?.MisconceptionId);
                    if (actualQuestion != expectedQuestion)
                    {
                        throw StepError(index, $"expected {expectedQuestion}, got {actualQuestion}.");
                    }
                    break;
                }
                case "assert_equivalent_answers":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    var fractions = step.Fractions ?? throw StepError(index, "provide equivalent fractions.");
                    if (fractions.Length < 2)
                    {
                        throw StepError(index, "provide at least two fractions to compare.");
                    }

                    foreach (var fraction in fractions)
                    {
                        var command = new ClinicCommand(ClinicCommandKind.SubmitExact, JobRunId: job.JobRunId,
                            Numerator: fraction.Numerator, Denominator: fraction.Denominator);
                        var next = ClinicCommandRunner.TryApply(board, checkpoint, command, out _)?.Attempt.Snapshot.ActiveChallenge;
                        if (next is not { IsSolved: true } || next.JobRunId != job.JobRunId || next.Outcome != "Supported")
                        {
                            throw StepError(index, $"{fraction.Numerator}/{fraction.Denominator} did not solve the retry.");
                        }
                    }
                    break;
                }
                case "round_trip_save":
                {
                    var saved = store.LoadLatestInProgress() ?? throw StepError(index, "the save was not found.");
                    if (!ClinicCommandRunner.Matches(checkpoint, saved))
                    {
                        throw StepError(index, "the save differs from the current checkpoint.");
                    }
                    checkpoint = ClinicCommandRunner.CreateCheckpoint(board, saved.AttemptId, saved);
                    state = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
                    activeJob = checkpoint.Snapshot.ActiveChallenge;
                    break;
                }
                case "request_hint":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    Apply(index, new(ClinicCommandKind.RequestHint, JobRunId: job.JobRunId));
                    break;
                }
                case "cancel_repair":
                case "confirm_repair":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active job.");
                    var kind = step.Action == "confirm_repair" ? ClinicCommandKind.ConfirmRepair : ClinicCommandKind.CancelRepair;
                    Apply(index, new(kind, JobRunId: job.JobRunId));
                    break;
                }
                case "deliver":
                {
                    var route = board.Routes.SingleOrDefault(route => route.ContentId == step.RouteId)
                        ?? throw StepError(index, $"unknown delivery route '{step.RouteId}'.");
                    Apply(index, new(ClinicCommandKind.Deliver, Crossing: route.Id, Crates: step.Crates));
                    break;
                }
                default:
                    throw StepError(index, $"unsupported action '{step.Action}'.");
            }

            if (activeJob is not null && activeJob.JobRunId != jobRunId)
            {
                throw StepError(index, "the repair question changed its job-run ID.");
            }
        }

        var unmet = board.RequiredObjectives.Where(id => !state.IsObjectiveMet(id)).ToArray();
        if (unmet.Length > 0 || activeJob is not null)
        {
            throw new InvalidDataException(
                $"Scenario '{scenario.Id}' did not finish the mission. Unmet objectives: " +
                $"{string.Join(", ", unmet)}. Active repair: {activeJob is not null}.");
        }

        var expected = scenario.Expected;
        var openRoutes = new HashSet<string>(
            board.Routes.Where(route => state.IsOpen(route.Id)).Select(route => route.ContentId));
        if (state.TimberQuarters != expected.TimberQuarters || state.DepotCrates != expected.DepotCrates ||
            state.ClinicCrates != expected.ClinicCrates || state.DeliveryTrips != expected.DeliveryTrips ||
            !openRoutes.SetEquals(expected.OpenRouteIds))
        {
            throw new InvalidDataException(
                $"Scenario '{scenario.Id}' ended with {state.TimberQuarters} timber quarters, " +
                $"{state.DepotCrates} depot crates, {state.ClinicCrates} clinic crates, " +
                $"{state.DeliveryTrips} trips and open routes [{string.Join(", ", openRoutes)}]. " +
                "These do not match the expected result.");
        }

        ClinicReplayVerifier.Verify(board, checkpoint.AttemptId, store.LoadReplay(checkpoint.AttemptId));
        return state;

        void Apply(int index, ClinicCommand command)
        {
            var result = ClinicCommandRunner.TryApply(board, checkpoint, command, out var rejection);
            if (scenario.Steps[index].ExpectRejected)
            {
                if (result is not null)
                {
                    throw StepError(index, $"expected {command.Kind} to be rejected.");
                }
                return;
            }

            if (result is null)
            {
                throw StepError(index, rejection ?? $"{command.Kind} was rejected.");
            }
            if (!store.AppendCommand(checkpoint, command, result))
            {
                throw StepError(index, "the checkpoint changed while recording the command.");
            }

            checkpoint = result.Attempt;
            state = ClinicMissionState.FromSnapshot(board, checkpoint.Snapshot);
            activeJob = checkpoint.Snapshot.ActiveChallenge;
        }

        InvalidDataException StepError(int index, string message) =>
            new($"Scenario '{scenario.Id}', step {index + 1}: {message}");
    }
}
