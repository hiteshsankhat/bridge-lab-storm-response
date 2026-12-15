#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed record MissionScenario(
    string Id, string MissionId, MissionScenarioStep[] Steps, MissionScenarioResult Expected);

public sealed record MissionScenarioStep(
    string Action, string? JobId = null, string? ChoiceId = null,
    string? RouteId = null, int? Crates = null);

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
                    break;
                }
                case "submit_answer":
                {
                    var job = activeJob ?? throw StepError(index, "there is no active question.");
                    var answer = state.GetChallenge(job).Answer;
                    var choice = Array.FindIndex(answer.Options, option => option.Id == step.ChoiceId);
                    activeJob = state.SubmitAnswer(job, choice)
                        ?? throw StepError(index, $"invalid answer '{step.ChoiceId}' for the active question.");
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
                    if (!state.TryCommitRepair(job))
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
