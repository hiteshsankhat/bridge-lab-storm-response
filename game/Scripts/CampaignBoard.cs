#nullable enable

using Godot;
using Microsoft.Data.Sqlite;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;

public partial class CampaignBoard : Control
{
    public CampaignCommandRunner? Rules { get; set; }
    public SavedClinicAttempt? ResumeAttempt { get; set; }
    public MissionLaunch? Launch { get; set; }

    public override void _Ready()
    {
        var scroll = GetNode<ScrollContainer>("Page/BoardScroll");
        var content = scroll.GetNode<VBoxContainer>("Content");
        var statusCard = content.GetNode<PanelContainer>("ActionStatus");
        var status = statusCard.GetNode<Label>("Message");
        var footer = content.GetNode<HFlowContainer>("Footer");
        var back = footer.GetNode<Button>("Back");
        var restart = footer.GetNode<Button>("Restart");
        back.Text = Launch?.ReturnLabel ?? "Mission selection";
        back.Pressed += () => GodotMissionPacks.ReturnFromMission(GetTree(), Launch);

        void ShowStatus(string message)
        {
            status.Text = message;
            statusCard.Visible = message.Length > 0;
        }

        if (Rules is not { } rules)
        {
            ShowStatus("Open a mission from the campaign to play this board.");
            back.GrabFocus();
            return;
        }

        var mission = rules.Mission;
        var power = mission.Power;
        var supply = mission.Supplies;
        GetNode<Label>("Header/Bar/Context").Text = mission.Title;
        var store = new ClinicSaveStore(Launch?.DatabasePath ?? ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
        var saved = ResumeAttempt;
        SavedClinicAttempt checkpoint;
        try
        {
            var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
            checkpoint = rules.CreateCheckpoint(attemptId, saved);
            checkpoint = Launch?.BindAssignment(checkpoint) ?? checkpoint;
        }
        catch (InvalidDataException error)
        {
            ShowStatus(error.Message);
            back.GrabFocus();
            return;
        }
        bool initialized = false;
        CampaignProgress Progress() => checkpoint.Snapshot.Campaign!;

        var board = content.GetNode<VBoxContainer>("Board");
        board.GetNode<Label>("Goal").Text = mission.Briefing;
        var stock = board.GetNode<HFlowContainer>("StockStrip");
        var firstMetric = stock.GetNode<Label>("First/Row/Value");
        var secondMetric = stock.GetNode<Label>("Second/Row/Value");
        var thirdMetric = stock.GetNode<Label>("Third/Row/Value");
        stock.GetNode<PanelContainer>("Third").Visible = supply is not null;
        if (supply is not null)
            stock.GetNode<Label>("Second/Row/Mark").Text = "▰";

        var map = board.GetNode<MissionMapView>("Layout/MapPanel/MissionMap");
        map.SetMission(mission);
        var objectives = board.GetNode<HFlowContainer>("Layout/MapPanel/Objectives");
        var bonus = board.GetNode<PanelContainer>("Layout/MapPanel/Bonus");
        var bonusText = bonus.GetNode<Label>("Message");
        bonus.Visible = supply is not null;

        var planner = board.GetNode<VBoxContainer>("Layout/PlanCard/Body");
        var siteTitle = planner.GetNode<Label>("PlannerHeading/SelectedSite");
        var siteStatus = planner.GetNode<Label>("SiteStatus");
        var actions = planner.GetNode<VBoxContainer>("Planner");
        var siteSelect = actions.GetNode<OptionButton>("Fields/Site/Select");
        var quantity = actions.GetNode<SpinBox>("Fields/Quantity/Value");
        var plan = actions.GetNode<Label>("PlanPreview/Message");
        var planIssue = actions.GetNode<Label>("PlanIssue");
        var start = actions.GetNode<Button>("Start");
        var delivery = actions.GetNode<VBoxContainer>("Delivery");
        var routeSelect = delivery.GetNode<OptionButton>("Route");
        var routeDetails = delivery.GetNode<Label>("RouteDetails");
        var deliver = delivery.GetNode<Button>("Deliver");
        var deadEnd = planner.GetNode<PanelContainer>("DeadEnd");
        var deadEndReason = deadEnd.GetNode<Label>("Body/Reason");

        delivery.Visible = supply is not null;
        if (supply is not null)
        {
            actions.GetNode<Label>("Fields/Site/Caption").Text = "Shelter";
            actions.GetNode<Label>("Fields/Quantity/Caption").Text = "Kits per action";
            start.Text = "Assemble kits";
        }

        var panel = content.GetNode<PanelContainer>("ChallengePanel");
        var questionBody = panel.GetNode<VBoxContainer>("Body");
        var jobTitle = questionBody.GetNode<Label>("Job");
        var question = questionBody.GetNode<Label>("Question");
        var inputs = questionBody.GetNode<VBoxContainer>("AnswerLayout/Inputs");
        var answerRow = inputs.GetNode<HFlowContainer>("AnswerRow");
        var numerator = answerRow.GetNode<LineEdit>("Fraction/Numerator");
        var denominator = answerRow.GetNode<LineEdit>("Fraction/Denominator");
        var unit = answerRow.GetNode<Label>("Fraction/Unit");
        var submit = answerRow.GetNode<Button>("Submit");
        var feedbackCard = inputs.GetNode<PanelContainer>("Feedback");
        var feedback = feedbackCard.GetNode<Label>("Message");
        var hintPanel = questionBody.GetNode<PanelContainer>("AnswerLayout/HintPanel");
        var hintGrid = hintPanel.GetNode<GridContainer>("Body/Values");
        var hintText = hintPanel.GetNode<Label>("Body/Message");
        var hint = questionBody.GetNode<Button>("Controls/Hint");
        var confirm = questionBody.GetNode<Button>("Controls/Confirm");
        var cancel = questionBody.GetNode<Button>("Controls/Cancel");
        cancel.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Escape }] };

        var debrief = content.GetNode<HFlowContainer>("DebriefPanel");
        var debriefMap = debrief.GetNode<MissionMapView>("MissionMap");
        debriefMap.SetMission(mission);
        var resultBody = debrief.GetNode<VBoxContainer>("Results/Body");
        var resultTitle = resultBody.GetNode<Label>("Title");
        var facts = resultBody.GetNode<VBoxContainer>("Facts");
        var skills = resultBody.GetNode<Label>("Skills");
        var replay = resultBody.GetNode<Button>("Controls/Replay");
        var resultBack = resultBody.GetNode<Button>("Controls/Back");
        resultBack.Text = back.Text;
        resultBack.Pressed += () => GodotMissionPacks.ReturnFromMission(GetTree(), Launch);
        if (Launch?.AssignmentId is not null)
            ClassroomSync.ShowAttemptStatus(content, store, checkpoint.AttemptId);

        var sites = power?.Sites.Select(site => (Id: site.SiteId, site.Name, Required: site.RequiredHours)).ToArray()
            ?? supply!.Shelters.Select(site => (Id: site.SiteId, site.Name, Required: site.RequiredKits)).ToArray();
        var siteRows = new Label[sites.Length];
        for (int index = 0; index < sites.Length; index++)
        {
            siteSelect.AddItem(sites[index].Name);
            var card = new PanelContainer
            {
                ThemeTypeVariation = "MetricCard",
                CustomMinimumSize = new Vector2(172, 0),
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            siteRows[index] = new Label { ThemeTypeVariation = "MetricLabel", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            card.AddChild(siteRows[index]);
            objectives.AddChild(card);
        }
        var bonusRoute = supply is null ? null : mission.Routes.Single(route => route.Id == supply.BonusRouteId);
        PackRoute[] routes = [];
        string? displayedJob = null;
        bool wasHintShown = false;
        ClinicCommand Allocation() => new(power is not null ? ClinicCommandKind.AllocatePower : ClinicCommandKind.AssembleKits,
            SiteId: sites[siteSelect.Selected].Id, Quantity: (int)quantity.Value);
        PackRoute? SelectedRoute()
        {
            int index = routeSelect.Selected;
            return index >= 0 && index < routes.Length ? routes[index] : null;
        }
        ClinicCommand Deliver(PackRoute route) =>
            new(ClinicCommandKind.DeliverKits, SiteId: route.To, RouteId: route.Id, Quantity: (int)quantity.Value);

        void RefreshChoices(string? routeId = null)
        {
            if (power is not null)
            {
                var site = power.Sites[siteSelect.Selected];
                quantity.MinValue = 1;
                quantity.MaxValue = site.MaxHours;
                quantity.MinValue = site.RequiredHours;
                quantity.SetValueNoSignal(site.RequiredHours);
                return;
            }

            var shelter = supply!.Shelters[siteSelect.Selected];
            quantity.MaxValue = shelter.RequiredKits;
            quantity.SetValueNoSignal(1);
            routes = mission.Routes.Where(route => route.To == shelter.SiteId).ToArray();
            routeSelect.Clear();
            foreach (var route in routes)
            {
                string closed = route.InitialStatus == "blocked" ? " · Blocked" : "";
                routeSelect.AddItem($"{route.Name} · {route.Capacity} {Kits(route.Capacity)}/trip{closed}");
            }
            if (routes.Length > 0)
            {
                int selected = Array.FindIndex(routes, route => route.Id == routeId);
                routeSelect.Select(Math.Max(0, selected));
            }
        }

        void RefreshPlan()
        {
            var selected = sites[siteSelect.Selected];
            var progress = Progress();
            var site = progress.Site(selected.Id);
            int count = (int)quantity.Value;
            bool ready = power is not null ? site.Hours >= selected.Required : site.Assembled + site.Delivered >= selected.Required;
            var route = SelectedRoute();
            siteTitle.Text = selected.Name;
            if (power is not null)
            {
                var rate = power.Sites[siteSelect.Selected].Rate.ToFuelQuarters("L/h");
                siteStatus.Text = $"{site.Hours}/{selected.Required} h powered";
                plan.Text = ready ? "Power requirement met" :
                    $"{CampaignCommandRunner.FormatFuel(rate)}/h  ·  Uses {CampaignCommandRunner.FormatFuel((long)rate * count)}";
            }
            else
            {
                var shelter = supply!.Shelters[siteSelect.Selected];
                siteStatus.Text = $"{site.Assembled} ready  ·  {site.Delivered}/{shelter.RequiredKits} delivered";
                plan.Text = ready
                    ? (site.Assembled > 0 ? $"{Amount(site.Assembled, "kit")} ready to deliver" : "Shelter order delivered")
                    : $"{Amount(count, "kit")} {(count == 1 ? "needs" : "need")} " +
                      $"{Amount((long)shelter.WaterPerKit * count, "water unit")} and {Amount((long)shelter.BlanketsPerKit * count, "blanket")}";
                var deliveryIssue = route is null ? "No delivery route serves this shelter." :
                    rules.GetActionRejection(progress, Deliver(route));
                routeDetails.Text = deliveryIssue ??
                    $"Carry {count} {Kits(count)} in this trip";
                deliver.Disabled = deliveryIssue is not null;
            }

            string? issue = rules.GetActionRejection(progress, Allocation());
            planIssue.Text = issue ?? "";
            planIssue.Visible = !ready && issue is not null;
            start.Disabled = issue is not null;
            map.SetCampaignProgress(progress, selected.Id, route?.Id);
        }

        void RefreshObjectives(CampaignProgress progress)
        {
            if (power is not null)
            {
                firstMetric.Text = $"Shared fuel   {CampaignCommandRunner.FormatFuel(progress.FuelQuarters)}";
                secondMetric.Text = $"Sites powered   {sites.Count(site => progress.Site(site.Id).Hours >= site.Required)}/{sites.Length}";
            }
            else
            {
                firstMetric.Text = $"Water   {progress.Water}";
                secondMetric.Text = $"Blankets   {progress.Blankets}";
                thirdMetric.Text = $"Delivery trips   {progress.Trips}";
                string destination = sites.Single(site => site.Id == bonusRoute!.To).Name;
                bonusText.Text = progress.BonusMet ? $"✓  One-trip bonus earned at {destination}" :
                    $"Optional · Use {bonusRoute!.Name.ToLowerInvariant()} to deliver the full order in one trip";
            }

            for (int index = 0; index < sites.Length; index++)
            {
                var (id, name, required) = sites[index];
                var site = progress.Site(id);
                int current = power is not null ? site.Hours : site.Delivered;
                string mark = current >= required ? "✓" : "○";
                string suffix = power is not null ? "h powered" : $"delivered · {site.Assembled} ready";
                siteRows[index].Text = $"{mark}  {name} · {current}/{required} {suffix}";
            }
        }

        void ShowFeedback(string message, bool solved = false)
        {
            feedback.Text = message;
            feedback.ThemeTypeVariation = solved ? "OpenText" : "FeedbackText";
            feedbackCard.ThemeTypeVariation = solved ? "StatusOpen" : "FeedbackCard";
            feedbackCard.Visible = message.Length > 0;
        }

        void ShowQuestion(CampaignQuestion job)
        {
            var challenge = rules.GetChallenge(job.ChallengeId);
            bool newQuestion = displayedJob != job.JobRunId;
            board.Hide();
            debrief.Hide();
            panel.Show();
            restart.Hide();
            var name = sites.Single(site => site.Id == job.Action.SiteId).Name;
            jobTitle.Text = job.Action.Kind switch
            {
                ClinicCommandKind.AllocatePower => $"Power allocation · {name}",
                ClinicCommandKind.AssembleKits => $"Kit assembly · {name}",
                _ => $"Delivery plan · {name}"
            };
            question.Text = challenge.Prompt;
            unit.Text = challenge.Answer.Expected.Unit;
            answerRow.Visible = !job.Solved;
            confirm.Visible = job.Solved;
            hint.Visible = !job.Solved && !job.UsedHint && !string.IsNullOrWhiteSpace(challenge.Hint);
            hintPanel.Visible = job.UsedHint;
            if (job.UsedHint && (newQuestion || !wasHintShown))
            {
                hintText.Text = challenge.Hint ?? "";
                hintText.Visible = hintText.Text.Length > 0;
                RenderHintTable(hintGrid, challenge.VisualModel);
            }
            wasHintShown = job.UsedHint;
            ShowFeedback(job.Solved ? challenge.SuccessFeedback : job.WrongAnswers > 0 ? challenge.RetryFeedback : "", job.Solved);
            if (newQuestion)
            {
                numerator.Clear();
                denominator.Text = "1";
                displayedJob = job.JobRunId;
                scroll.ScrollVertical = 0;
                if (!job.Solved)
                    numerator.GrabFocus();
            }
            if (job.Solved)
                confirm.GrabFocus();
        }

        void ShowDebrief(CampaignProgress progress)
        {
            board.Hide();
            panel.Hide();
            footer.Hide();
            debrief.Show();
            debriefMap.SetCampaignProgress(progress);
            resultTitle.Text = power is not null ? "Power restored" : "Shelters supplied";
            foreach (var (id, name, required) in sites)
            {
                var site = progress.Site(id);
                AddFact(facts, power is not null ? $"{name} · {site.Hours}/{required} h powered" :
                    $"{name} · {site.Delivered}/{required} {Kits(required)} delivered");
            }
            if (power is not null)
            {
                AddFact(facts, $"{CampaignCommandRunner.FormatFuel(progress.FuelQuarters)} fuel left");
            }
            else
            {
                AddFact(facts, $"{progress.Trips} {(progress.Trips == 1 ? "delivery trip" : "delivery trips")}");
                AddFact(facts, $"{Amount(progress.Water, "water unit")} · {Amount(progress.Blankets, "blanket")} left");
                AddFact(facts, progress.BonusMet ? "One-trip bonus earned" : "One-trip bonus incomplete", progress.BonusMet);
            }
            skills.Text = Briefing.FormatSkills(progress.Results.Select(item => (item.SkillId, item.Outcome))).TrimStart();
            skills.Visible = skills.Text.Length > 0;
            scroll.ScrollVertical = 0;
            replay.GrabFocus();
        }

        void Refresh()
        {
            var progress = Progress();
            if (progress.IsComplete)
            {
                ShowDebrief(progress);
                return;
            }
            if (progress.Question is { } job)
            {
                ShowQuestion(job);
                return;
            }

            if (displayedJob is not null)
                scroll.ScrollVertical = 0;
            displayedJob = null;
            panel.Hide();
            debrief.Hide();
            board.Show();
            actions.Visible = progress.DeadEnd is null;
            deadEnd.Visible = !actions.Visible;
            restart.Show();
            if (progress.DeadEnd is { } reason)
            {
                deadEndReason.Text = reason;
                restart.GrabFocus();
            }
            RefreshObjectives(progress);
            RefreshPlan();
        }

        bool Initialize()
        {
            try
            {
                initialized = store.InitializeAttempt(checkpoint, saved);
                if (!initialized)
                    ShowStatus("This attempt changed. Reopen it from mission selection.");
                return initialized;
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                ShowStatus("Progress could not be saved. Try again.");
                GD.PushError(error.Message);
                return false;
            }
        }

        void Run(ClinicCommand command)
        {
            var accepted = rules.TryApply(checkpoint, command, out var rejection);
            if (accepted is null)
            {
                ShowStatus(rejection ?? "This action is unavailable.");
                return;
            }
            if (!initialized && !Initialize())
                return;

            try
            {
                if (!store.AppendCommand(checkpoint, command, accepted))
                {
                    ShowStatus("This attempt changed. Reopen it from mission selection.");
                    return;
                }
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                ShowStatus("Progress could not be saved. Try again.");
                GD.PushError(error.Message);
                return;
            }

            var wasAnswering = Progress().Question is not null;
            GameplayAudio.AfterSave(this, checkpoint, accepted, command);
            checkpoint = accepted.Attempt;
            ShowStatus("");
            Refresh();
            if (wasAnswering && Progress() is { Question: null, IsComplete: false, DeadEnd: null })
            {
                if (delivery.Visible && !deliver.Disabled)
                    deliver.GrabFocus();
                else if (!start.Disabled)
                    start.GrabFocus();
                else
                    siteSelect.GrabFocus();
            }
        }

        void Submit()
        {
            if (Progress().Question is not { Solved: false } job)
                return;

            if (!int.TryParse(numerator.Text, out var n) || n < 0)
            {
                ShowFeedback("Enter a non-negative whole number for the numerator.");
                numerator.GrabFocus();
                return;
            }
            if (!int.TryParse(denominator.Text, out var d) || d <= 0)
            {
                ShowFeedback("Enter a positive whole number for the denominator.");
                denominator.GrabFocus();
                return;
            }
            Run(new(ClinicCommandKind.SubmitExact, JobRunId: job.JobRunId, Numerator: n, Denominator: d));
        }

        void RunQuestion(ClinicCommandKind kind)
        {
            if (Progress().Question is { } job)
                Run(new(kind, JobRunId: job.JobRunId));
        }

        void ChooseSite(int index, string? routeId = null)
        {
            siteSelect.Select(index);
            ShowStatus("");
            RefreshChoices(routeId);
            RefreshPlan();
        }

        siteSelect.ItemSelected += index => ChooseSite((int)index);
        quantity.ValueChanged += _ => RefreshPlan();
        routeSelect.ItemSelected += _ => RefreshPlan();
        map.SitePicked += id =>
        {
            if (!actions.Visible)
                return;

            ChooseSite(Array.FindIndex(sites, site => site.Id == id));
            siteSelect.GrabFocus();
        };
        map.RoutePicked += id =>
        {
            if (!delivery.IsVisibleInTree())
                return;

            var route = mission.Routes.Single(item => item.Id == id);
            int site = Array.FindIndex(sites, item => item.Id == route.To);
            if (site != siteSelect.Selected)
            {
                ChooseSite(site, route.Id);
            }
            else
            {
                routeSelect.Select(Array.FindIndex(routes, item => item.Id == route.Id));
                RefreshPlan();
            }
            routeSelect.GrabFocus();
        };

        start.Pressed += () => Run(Allocation());
        deliver.Pressed += () =>
        {
            if (SelectedRoute() is { } route)
                Run(Deliver(route));
        };
        submit.Pressed += Submit;
        numerator.TextSubmitted += _ => denominator.GrabFocus();
        denominator.TextSubmitted += _ => Submit();
        hint.Pressed += () => RunQuestion(ClinicCommandKind.RequestHint);
        cancel.Pressed += () => RunQuestion(ClinicCommandKind.CancelCampaignJob);
        confirm.Pressed += () => RunQuestion(ClinicCommandKind.ConfirmCampaignJob);

        void StartFresh()
        {
            try
            {
                GodotMissionPacks.OpenMission(GetTree(), rules.Pack, mission, launch: Launch);
            }
            catch (Exception error) when (error is IOException or InvalidDataException)
            {
                ShowStatus(error.Message);
            }
        }
        restart.Pressed += StartFresh;
        replay.Pressed += StartFresh;

        siteSelect.Select(0);
        RefreshChoices();
        Initialize();
        Refresh();
        if (board.Visible && actions.Visible)
            siteSelect.GrabFocus();
    }

    private static string Amount(long count, string unit) => $"{count} {unit}{(count == 1 ? "" : "s")}";
    private static string Kits(int count) => count == 1 ? "kit" : "kits";

    private static void RenderHintTable(GridContainer grid, PackVisualModel? visual)
    {
        foreach (var child in grid.GetChildren())
        {
            grid.RemoveChild(child);
            child.QueueFree();
        }
        grid.Visible = visual?.Type == "ratio_table";
        if (visual is not { Type: "ratio_table", ColumnLabels: { } headings, Rows: { } rows })
            return;

        foreach (string value in headings.Concat(rows.SelectMany(row => row)))
        {
            var tile = new PanelContainer { ThemeTypeVariation = "FractionSegment", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            tile.AddChild(new Label
            {
                Text = value,
                ThemeTypeVariation = "MetricLabel",
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            });
            grid.AddChild(tile);
        }
    }

    private static void AddFact(VBoxContainer facts, string text, bool earned = true)
    {
        var row = new HBoxContainer();
        var marker = new PanelContainer { ThemeTypeVariation = earned ? "StatusOpen" : "MetricCard" };
        marker.AddChild(new Label { Text = earned ? "✓" : "○", ThemeTypeVariation = earned ? "CheckText" : "MetricLabel" });
        row.AddChild(marker);
        row.AddChild(new Label
        {
            Text = text,
            ThemeTypeVariation = "ResultText",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        });
        facts.AddChild(row);
    }
}
