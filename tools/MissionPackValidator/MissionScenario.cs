#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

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
        MissionPackValidator.RequireId(scenario.Id, "scenario ID");
        if (scenario.MissionId != board.PackReference.MissionId)
        {
            throw new InvalidDataException($"Scenario '{scenario.Id}' does not belong to this mission.");
        }

        var state = new ClinicMissionState(board);
        ClinicChallengeSnapshot? activeJob = null;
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
                    activeJob = state.TryStartRepairJob(route.Id, activeJob,
                        $"{scenario.Id}-{index + 1}", out var rejection)
                        ?? throw StepError(index, rejection ?? "could not start repair.");
                    jobRunId = activeJob.JobRunId;
                    break;
                }
                case "submit_answer":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    ClinicChallengeSnapshot? next;
                    if (step is { ChoiceId: { } choiceId, Numerator: null, Denominator: null })
                    {
                        var answer = state.GetChallenge(job).Answer;
                        var choice = Array.FindIndex(answer.Options, option => option.Id == choiceId);
                        next = state.SubmitAnswer(job, choice);
                    }
                    else if (step is { ChoiceId: null, Numerator: int numerator, Denominator: int denominator })
                    {
                        next = state.SubmitExactAnswer(job, numerator, denominator);
                    }
                    else
                    {
                        throw StepError(index, "supply one choice ID or a numerator and denominator.");
                    }

                    if (step.ExpectRejected)
                    {
                        if (next is not null)
                        {
                            throw StepError(index, "expected the answer input to be rejected.");
                        }
                    }
                    else
                    {
                        activeJob = next ?? throw StepError(index, "invalid answer input for the active question.");
                    }
                    break;
                }
                case "accept_practice":
                case "decline_practice":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    activeJob = state.DecidePractice(job, step.Action == "accept_practice")
                        ?? throw StepError(index, "there is no practice offer to act on.");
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
                        var next = state.SubmitExactAnswer(job, fraction.Numerator, fraction.Denominator);
                        if (next is not { IsSolved: true } || next.JobRunId != job.JobRunId || next.Outcome != "Supported")
                        {
                            throw StepError(index, $"{fraction.Numerator}/{fraction.Denominator} did not solve the retry.");
                        }
                    }
                    break;
                }
                case "round_trip_save":
                {
                    var json = JsonSerializer.Serialize(state.CreateSnapshot() with { ActiveChallenge = activeJob });
                    var snapshot = JsonSerializer.Deserialize<ClinicMissionSnapshot>(json)
                        ?? throw StepError(index, "the save did not deserialize.");
                    state = ClinicMissionState.FromSnapshot(board, snapshot);
                    activeJob = snapshot.ActiveChallenge;
                    break;
                }
                case "request_hint":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    activeJob = state.RequestHint(job)
                        ?? throw StepError(index, "the active question cannot take a hint.");
                    break;
                }
                case "confirm_repair":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active job.");
                    var committed = state.TryCommitRepair(job);
                    if (step.ExpectRejected)
                    {
                        if (committed)
                        {
                            throw StepError(index, "the repair committed before the job question was solved.");
                        }
                        break;
                    }

                    if (!committed)
                    {
                        throw StepError(index, state.GetRepairRejection(job.Crossing) ??
                            "solve the active question before confirming the repair.");
                    }
                    activeJob = null;
                    break;
                }
                case "deliver":
                {
                    if (activeJob is not null)
                    {
                        throw StepError(index, "close the repair question before delivering.");
                    }

                    var route = board.Routes.SingleOrDefault(route => route.ContentId == step.RouteId)
                        ?? throw StepError(index, $"unknown delivery route '{step.RouteId}'.");
                    int crates = step.Crates ?? 0;
                    if (!state.TryDeliver(route.Id, crates))
                    {
                        throw StepError(index, state.GetDeliveryRejection(route.Id, crates) ??
                            "delivery failed.");
                    }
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

        return state;

        InvalidDataException StepError(int index, string message) =>
            new($"Scenario '{scenario.Id}', step {index + 1}: {message}");
    }
}
