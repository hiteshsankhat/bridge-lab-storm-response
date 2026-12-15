#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public sealed record CampaignSiteProgress(string SiteId, int Hours = 0, int Assembled = 0, int Delivered = 0);

public sealed record CampaignQuestion(ClinicCommand Action, string JobRunId, string ChallengeId,
    int WrongAnswers = 0, bool UsedHint = false, bool Solved = false);

public sealed record CampaignSkillResult(string JobRunId, string ChallengeId, string SkillId,
    string Outcome, bool Committed);

public sealed record CampaignProgress(int FuelQuarters, int Water, int Blankets, CampaignSiteProgress[] Sites,
    CampaignSkillResult[] Results, CampaignQuestion? Question = null, int Trips = 0,
    bool BonusMet = false, bool IsComplete = false, string? DeadEnd = null)
{
    public CampaignSiteProgress Site(string id) => Sites.Single(site => site.SiteId == id);
}

public sealed class CampaignCommandRunner
{
    public MissionPack Pack { get; }
    public PackMission Mission { get; }
    public MissionPackReference Reference => new(Pack.Id, Pack.Version, Mission.Id);
    private readonly Dictionary<string, PackChallenge> _challenges;

    public CampaignCommandRunner(MissionPack pack, PackMission mission)
    {
        if (!mission.UsesCampaignRules)
        {
            throw new InvalidDataException($"Mission '{mission.Id}' requires the Clinic Crossing rules.");
        }
        Pack = pack;
        Mission = mission;
        _challenges = pack.Challenges.ToDictionary(challenge => challenge.Id);
    }

    public PackChallenge GetChallenge(string id) => _challenges[id];

    public SavedClinicAttempt CreateCheckpoint(string attemptId, SavedClinicAttempt? saved = null)
    {
        if (saved is not null)
        {
            var metadata = saved.Snapshot.Metadata;
            if (saved.AttemptId != attemptId || saved.Snapshot.Campaign is null || metadata is null ||
                MissionPackLoader.ReadSavedReference(metadata) != Reference ||
                metadata.MissionVersion != Mission.Version || metadata.RulesVersion != ClinicAttemptMetadata.CurrentRulesVersion)
            {
                throw new InvalidDataException("The save does not match this mission and rules version.");
            }
            return saved;
        }

        var power = Mission.Power;
        var supplies = Mission.Supplies;
        var ids = power?.Sites.Select(site => site.SiteId) ?? supplies!.Shelters.Select(site => site.SiteId);
        var initial = new CampaignProgress(power?.Fuel.ToFuelQuarters("L") ?? 0,
            supplies?.Water ?? 0, supplies?.Blankets ?? 0,
            ids.Select(id => new CampaignSiteProgress(id)).ToArray(), []);
        var info = ClinicAttemptMetadata.Start(attemptId, Reference, Mission.Version);
        return new SavedClinicAttempt(attemptId, new ClinicMissionSnapshot(0, 0, 0, 0, false, false,
            Metadata: info, Campaign: CheckObjectives(initial)), "");
    }

    public AcceptedClinicCommand? TryApply(SavedClinicAttempt attempt, ClinicCommand command, out string? rejection)
    {
        var progress = attempt.Snapshot.Campaign
            ?? throw new InvalidDataException("Missing campaign progress.");
        if (progress.IsComplete || progress.DeadEnd is not null)
        {
            return Reject(progress.IsComplete ? "This mission is complete." : progress.DeadEnd!, out rejection);
        }

        rejection = null;
        long sequence = checked(attempt.Snapshot.CommandSequence + 1);
        List<ClinicLearningUpdate> events = [];
        if (command.Kind is ClinicCommandKind.AllocatePower or ClinicCommandKind.AssembleKits or ClinicCommandKind.DeliverKits)
        {
            if (progress.Question is not null)
            {
                return Reject("Finish or cancel the current question first.", out rejection);
            }
            if (GetActionRejection(progress, command) is { } reason)
            {
                return Reject(reason, out rejection);
            }

            string? challengeId = ChallengeFor(progress, command);
            if (challengeId is null)
            {
                progress = ApplyAction(progress, command);
            }
            else
            {
                challengeId = GetChallenge(challengeId).ChooseOpeningVariant(GetChallenge, attempt.Snapshot.Metadata, sequence).Id;
                var runId = FormattableString.Invariant($"{attempt.AttemptId}-job-{sequence}");
                progress = progress with { Question = new CampaignQuestion(command, runId, challengeId) };
                events.Add(new("job_started", runId, challengeId));
            }
        }
        else
        {
            if (progress.Question is not { } job || command.JobRunId != job.JobRunId)
            {
                return Reject("This command does not match the current question.", out rejection);
            }

            var challenge = GetChallenge(job.ChallengeId);
            switch (command.Kind)
            {
                case ClinicCommandKind.SubmitExact when !job.Solved &&
                    command.Numerator is >= 0 && command.Denominator is > 0:
                    var correct = challenge.Answer.MatchesFraction(command.Numerator.Value, command.Denominator.Value);
                    events.Add(new("answer_submitted", job.JobRunId, challenge.Id, new ClinicAnswerSubmission(
                        challenge.Id, ClinicQuestionPhase.Main, correct, Numerator: command.Numerator,
                        Denominator: command.Denominator)));
                    progress = progress with
                    {
                        Question = job with { Solved = correct, WrongAnswers = job.WrongAnswers + (correct ? 0 : 1) }
                    };
                    break;
                case ClinicCommandKind.RequestHint when !job.Solved && !job.UsedHint && !string.IsNullOrWhiteSpace(challenge.Hint):
                    progress = progress with { Question = job with { UsedHint = true } };
                    events.Add(new("hint_requested", job.JobRunId, challenge.Id));
                    break;
                case ClinicCommandKind.ConfirmCampaignJob when job.Solved:
                case ClinicCommandKind.CancelCampaignJob:
                    bool committed = command.Kind == ClinicCommandKind.ConfirmCampaignJob;
                    if (committed && GetActionRejection(progress, job.Action) is { } reason)
                    {
                        return Reject(reason, out rejection);
                    }
                    if (committed)
                    {
                        progress = ApplyAction(progress, job.Action);
                    }
                    var outcome = !job.Solved ? "Incomplete" : job.UsedHint || job.WrongAnswers > 0
                        ? "Supported" : "Independent";
                    progress = progress with
                    {
                        Question = null,
                        Results = job.Solved
                            ? [.. progress.Results, new(job.JobRunId, challenge.Id, challenge.SkillId, outcome, committed)]
                            : progress.Results
                    };
                    events.Add(new("job_closed", job.JobRunId, challenge.Id, Outcome: outcome));
                    break;
                default:
                    return Reject("Enter a non-negative numerator and a positive denominator, or solve this question before confirming.", out rejection);
            }
        }

        return new AcceptedClinicCommand(attempt with
        {
            Snapshot = attempt.Snapshot with { Campaign = CheckObjectives(progress), CommandSequence = sequence }
        }, events);
    }

    public string? GetActionRejection(CampaignProgress progress, ClinicCommand action)
    {
        if (action.Quantity is not > 0)
        {
            return "Choose a positive quantity.";
        }
        int quantity = action.Quantity.Value;
        if (action.Kind == ClinicCommandKind.AllocatePower && Mission.Power is { } power &&
            power.Sites.SingleOrDefault(site => site.SiteId == action.SiteId) is { } site)
        {
            if (progress.Site(site.SiteId).Hours > 0)
            {
                return $"{site.Name} already has power.";
            }
            if (quantity < site.RequiredHours || quantity > site.MaxHours)
            {
                return $"Choose {site.RequiredHours}–{site.MaxHours} hours for {site.Name}.";
            }
            return (long)site.Rate.ToFuelQuarters("L/h") * quantity > progress.FuelQuarters
                ? "The depot does not have enough fuel for this allocation." : null;
        }
        if (Mission.Supplies?.Shelters.SingleOrDefault(site => site.SiteId == action.SiteId) is not { } shelter)
        {
            return "Choose a valid site and action.";
        }

        var target = progress.Site(shelter.SiteId);
        int remaining = shelter.RequiredKits - target.Delivered;
        if (action.Kind == ClinicCommandKind.AssembleKits)
        {
            if (quantity > remaining - target.Assembled)
            {
                return $"{shelter.Name} needs fewer new kits.";
            }
            return (long)shelter.WaterPerKit * quantity > progress.Water ||
                (long)shelter.BlanketsPerKit * quantity > progress.Blankets
                ? $"The depot lacks ingredients for {shelter.Name}'s kits." : null;
        }
        if (action.Kind != ClinicCommandKind.DeliverKits ||
            Mission.Routes.SingleOrDefault(route => route.Id == action.RouteId && route.To == shelter.SiteId) is not { } route)
        {
            return $"Choose a supply route to {shelter.Name}.";
        }
        if (route.InitialStatus != "open")
        {
            return "This supply route is blocked.";
        }
        if (quantity > route.Capacity)
        {
            return $"{route.Name} carries at most {route.Capacity} kit(s) per trip.";
        }
        return quantity > target.Assembled ? $"Assemble enough kits for {shelter.Name} before delivering." : null;
    }

    private string? ChallengeFor(CampaignProgress progress, ClinicCommand action)
    {
        if (Mission.Power is { } power)
        {
            return power.Sites.Single(site => site.SiteId == action.SiteId).ChallengeId;
        }
        var supply = Mission.Supplies!;
        if (action.Kind == ClinicCommandKind.AssembleKits)
        {
            return supply.Shelters.Single(site => site.SiteId == action.SiteId).ChallengeId;
        }
        return progress.Results.Any(result => result.Committed && GetChallenge(supply.RouteChallengeId).IsOpeningVariant(result.ChallengeId))
            ? null : supply.RouteChallengeId;
    }

    private CampaignProgress ApplyAction(CampaignProgress progress, ClinicCommand action)
    {
        string id = action.SiteId!;
        int count = action.Quantity!.Value;
        var site = progress.Site(id);
        if (action.Kind == ClinicCommandKind.AllocatePower)
        {
            var power = Mission.Power!.Sites.Single(target => target.SiteId == id);
            return UpdateSite(progress, site with { Hours = count }) with
            {
                FuelQuarters = progress.FuelQuarters - power.Rate.ToFuelQuarters("L/h") * count
            };
        }

        var shelter = Mission.Supplies!.Shelters.Single(target => target.SiteId == id);
        if (action.Kind == ClinicCommandKind.AssembleKits)
        {
            return UpdateSite(progress, site with { Assembled = site.Assembled + count }) with
            {
                Water = progress.Water - shelter.WaterPerKit * count,
                Blankets = progress.Blankets - shelter.BlanketsPerKit * count
            };
        }
        return UpdateSite(progress, site with { Assembled = site.Assembled - count, Delivered = site.Delivered + count }) with
        {
            Trips = progress.Trips + 1,
            BonusMet = progress.BonusMet || (action.RouteId == Mission.Supplies.BonusRouteId && count == shelter.RequiredKits)
        };
    }

    private CampaignProgress CheckObjectives(CampaignProgress progress)
    {
        if (Mission.Power is { } power)
        {
            var outstanding = power.Sites.Where(site => progress.Site(site.SiteId).Hours < site.RequiredHours).ToArray();
            long needed = outstanding.Sum(site => (long)(site.RequiredHours - progress.Site(site.SiteId).Hours) *
                site.Rate.ToFuelQuarters("L/h"));
            var names = string.Join(", ", outstanding.Select(site => site.Name));
            return progress with
            {
                IsComplete = outstanding.Length == 0,
                DeadEnd = needed > progress.FuelQuarters
                    ? $"Cannot meet the power objective for {names}. Needs {FormatFuel(needed)}. The depot has {FormatFuel(progress.FuelQuarters)}."
                    : null
            };
        }

        var shelters = Mission.Supplies!.Shelters
            .Where(shelter => progress.Site(shelter.SiteId).Delivered < shelter.RequiredKits).ToArray();
        var isolated = shelters.Where(shelter => !Mission.Routes.Any(route =>
            route.To == shelter.SiteId && route.InitialStatus == "open")).Select(shelter => shelter.Name).ToArray();
        if (isolated.Length > 0)
        {
            return progress with { DeadEnd = $"No open supply route to {string.Join(", ", isolated)}." };
        }

        long water = 0;
        long blankets = 0;
        var needsAssembly = new List<string>();
        foreach (var shelter in shelters)
        {
            var site = progress.Site(shelter.SiteId);
            int needed = shelter.RequiredKits - site.Delivered - site.Assembled;
            if (needed > 0)
            {
                water += (long)needed * shelter.WaterPerKit;
                blankets += (long)needed * shelter.BlanketsPerKit;
                needsAssembly.Add(shelter.Name);
            }
        }
        return progress with
        {
            IsComplete = shelters.Length == 0,
            DeadEnd = water > progress.Water || blankets > progress.Blankets
                ? $"Cannot finish the kit orders for {string.Join(", ", needsAssembly)}. The depot lacks supplies." : null
        };
    }

    public static string FormatFuel(long quarters)
    {
        int remainder = (int)(quarters % 4);
        return (quarters / 4, remainder) switch
        {
            (var whole, 0) => $"{whole} L",
            (0, 1) => "¼ L",
            (0, 2) => "½ L",
            (0, 3) => "¾ L",
            (var whole, 1) => $"{whole}¼ L",
            (var whole, 2) => $"{whole}½ L",
            (var whole, _) => $"{whole}¾ L"
        };
    }

    private static CampaignProgress UpdateSite(CampaignProgress progress, CampaignSiteProgress updated) =>
        progress with { Sites = Array.ConvertAll(progress.Sites, site => site.SiteId == updated.SiteId ? updated : site) };

    private static AcceptedClinicCommand? Reject(string message, out string? rejection)
    {
        rejection = message;
        return null;
    }
}
