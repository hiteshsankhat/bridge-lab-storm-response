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
        var page = new MarginContainer();
        AddChild(page);
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "top", "right", "bottom" })
        {
            page.AddThemeConstantOverride($"margin_{side}", 24);
        }

        var scroll = new ScrollContainer
        {
            FollowFocus = true,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        page.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(content);

        if (Rules is not { } rules)
        {
            AddLabel(content, "Open a mission from the campaign to play this board.");
            AddButton(content, "Mission selection").Pressed += ReturnToBriefing;
            return;
        }

        var mission = rules.Mission;
        var power = mission.Power;
        var supply = mission.Supplies;
        var title = AddLabel(content, mission.Title);
        title.AddThemeFontSizeOverride("font_size", 30);
        AddLabel(content, mission.Briefing);

        var store = new ClinicSaveStore(Launch?.DatabasePath ?? ProjectSettings.GlobalizePath(ClinicSaveStore.DatabasePath));
        var saved = ResumeAttempt;
        SavedClinicAttempt checkpoint;
        bool initialized = false;
        try
        {
            var attemptId = saved?.AttemptId ?? Guid.NewGuid().ToString("N");
            checkpoint = rules.CreateCheckpoint(attemptId, saved);
            checkpoint = Launch?.BindAssignment(checkpoint) ?? checkpoint;
        }
        catch (InvalidDataException error)
        {
            AddLabel(content, error.Message);
            AddButton(content, Launch?.ReturnLabel ?? "Mission selection").Pressed += ReturnToBriefing;
            return;
        }
        CampaignProgress Progress() => checkpoint.Snapshot.Campaign!;

        var stock = AddLabel(content);
        var mapView = new SubViewportContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        var viewport = new SubViewport { Disable3D = true };
        var map = new ClinicMap();
        content.AddChild(mapView);
        mapView.AddChild(viewport);
        viewport.AddChild(map);
        map.RenderRows(BuildRows(mission));
        var objectives = AddLabel(content);

        var controls = new VBoxContainer();
        content.AddChild(controls);
        var selection = new HBoxContainer();
        controls.AddChild(selection);
        AddLabel(selection, "Site").AutowrapMode = TextServer.AutowrapMode.Off;
        var siteSelect = new OptionButton();
        selection.AddChild(siteSelect);
        var names = power?.Sites.Select(site => site.Name) ?? supply!.Shelters.Select(site => site.Name);
        foreach (var name in names)
        {
            siteSelect.AddItem(name);
        }
        siteSelect.Select(0);
        AddLabel(selection, power is not null ? "Hours" : "Kits").AutowrapMode = TextServer.AutowrapMode.Off;
        var quantity = new SpinBox { MinValue = 1, Step = 1, AllowGreater = false, AllowLesser = false };
        selection.AddChild(quantity);
        var plan = AddLabel(controls);
        var start = AddButton(controls, power is not null ? "Plan power allocation" : "Assemble kits");
        var routeSelect = new OptionButton();
        var deliver = new Button { Text = "Deliver kits" };
        if (supply is not null)
        {
            var routeRow = new HBoxContainer();
            routeRow.AddThemeConstantOverride("separation", 8);
            controls.AddChild(routeRow);
            AddLabel(routeRow, "Route").AutowrapMode = TextServer.AutowrapMode.Off;
            routeRow.AddChild(routeSelect);
            routeRow.AddChild(deliver);
        }
        else
        {
            routeSelect.Free();
            deliver.Free();
        }

        var panel = new VBoxContainer();
        content.AddChild(panel);
        var question = AddLabel(panel);
        question.AddThemeFontSizeOverride("font_size", 20);
        var answerRow = new HBoxContainer();
        answerRow.AddThemeConstantOverride("separation", 8);
        panel.AddChild(answerRow);
        var numerator = new LineEdit { PlaceholderText = "Numerator", CustomMinimumSize = new Vector2(108, 0), MaxLength = 10 };
        var denominator = new LineEdit { PlaceholderText = "Denominator", CustomMinimumSize = new Vector2(116, 0), MaxLength = 10 };
        answerRow.AddChild(numerator);
        AddLabel(answerRow, "/").AutowrapMode = TextServer.AutowrapMode.Off;
        answerRow.AddChild(denominator);
        var unit = AddLabel(answerRow);
        unit.AutowrapMode = TextServer.AutowrapMode.Off;
        var submit = AddButton(answerRow, "Check answer");
        var feedback = AddLabel(panel);
        var hint = AddButton(panel, "Show hint");
        var hintText = AddLabel(panel);
        var confirm = AddButton(panel, "Confirm plan");
        var cancel = AddButton(panel, "Back to board");
        cancel.Shortcut = new Shortcut { Events = [new InputEventKey { Keycode = Key.Escape }] };

        var status = AddLabel(content);
        if (Launch?.AssignmentId is not null)
            ClassroomSync.ShowAttemptStatus(content, store, checkpoint.AttemptId);
        var restart = AddButton(content, "Restart mission");
        var back = AddButton(content, Launch?.ReturnLabel ?? "Mission selection");
        string? displayedJob = null;
        PackRoute[] routes = [];

        void RefreshChoices()
        {
            int index = siteSelect.Selected;
            if (power is not null)
            {
                var site = power.Sites[index];
                quantity.MaxValue = site.MaxHours;
                quantity.MinValue = site.RequiredHours;
                quantity.SetValueNoSignal(site.RequiredHours);
                return;
            }

            var shelter = supply!.Shelters[index];
            quantity.MaxValue = shelter.RequiredKits;
            quantity.SetValueNoSignal(1);
            routes = mission.Routes.Where(route => route.To == shelter.SiteId).ToArray();
            routeSelect.Clear();
            foreach (var route in routes)
            {
                routeSelect.AddItem($"{route.Name} · {route.Capacity} kit(s)/trip");
            }
            if (routes.Length > 0)
            {
                routeSelect.Select(0);
            }
            deliver.Disabled = routes.Length == 0;
        }

        void RefreshPlan()
        {
            int count = (int)quantity.Value;
            int index = siteSelect.Selected;
            if (power is not null)
            {
                var site = power.Sites[index];
                var rate = site.Rate.ToFuelQuarters("L/h");
                plan.Text = $"{site.Name} uses {CampaignCommandRunner.FormatFuel(rate)}/h. " +
                    $"This plan uses {CampaignCommandRunner.FormatFuel((long)rate * count)}.";
                start.Disabled = Progress().Site(site.SiteId).Hours > 0;
            }
            else
            {
                var shelter = supply!.Shelters[index];
                plan.Text = $"{count} kit(s) need {(long)shelter.WaterPerKit * count} water and " +
                    $"{(long)shelter.BlanketsPerKit * count} blankets.";
                var progress = Progress().Site(shelter.SiteId);
                start.Disabled = progress.Assembled + progress.Delivered >= shelter.RequiredKits;
            }
        }

        void Refresh()
        {
            var progress = Progress();
            if (power is not null)
            {
                stock.Text = $"Shared fuel  {CampaignCommandRunner.FormatFuel(progress.FuelQuarters)}";
                objectives.Text = "D Depot\n" + string.Join("\n", power.Sites.Select(site =>
                    $"{site.Marker} {site.Name}  {progress.Site(site.SiteId).Hours}/{site.RequiredHours} h required"));
                foreach (var site in power.Sites)
                {
                    map.UpdateMarker(site.Marker[0], progress.Site(site.SiteId).Hours >= site.RequiredHours);
                }
            }
            else
            {
                stock.Text = $"Depot stock  {progress.Water} water · {progress.Blankets} blankets · {progress.Trips} trip(s)";
                var bonus = mission.Routes.Single(route => route.Id == supply!.BonusRouteId);
                var bonusSite = supply!.Shelters.Single(shelter => shelter.SiteId == bonus.To);
                objectives.Text = "D Depot\n" + string.Join("\n", supply.Shelters.Select(site =>
                {
                    var state = progress.Site(site.SiteId);
                    return $"{site.Marker} {site.Name}  {state.Delivered}/{site.RequiredKits} delivered · {state.Assembled} ready";
                })) + $"\nOptional · Deliver {bonusSite.Name}'s order by {bonus.Name.ToLowerInvariant()} in one trip" +
                    (progress.BonusMet ? " ✓" : "");
                foreach (var shelter in supply.Shelters)
                {
                    map.UpdateMarker(shelter.Marker[0], progress.Site(shelter.SiteId).Delivered >= shelter.RequiredKits);
                }
            }

            RefreshPlan();
            controls.Visible = progress.Question is null && !progress.IsComplete && progress.DeadEnd is null;
            panel.Visible = progress.Question is not null;
            if (progress.IsComplete)
            {
                status.Text = "Mission complete" + Briefing.FormatSkills(progress.Results.Select(result =>
                    (result.SkillId, result.Outcome)));
                restart.Text = "Replay mission";
                back.GrabFocus();
            }
            else if (progress.DeadEnd is { } reason)
            {
                status.Text = reason;
                restart.GrabFocus();
            }
            else if (progress.Question is { } job)
            {
                var challenge = rules.GetChallenge(job.ChallengeId);
                question.Text = challenge.Prompt;
                unit.Text = challenge.Answer.Expected.Unit;
                answerRow.Visible = !job.Solved;
                confirm.Visible = job.Solved;
                hint.Visible = !job.Solved && !job.UsedHint && !string.IsNullOrWhiteSpace(challenge.Hint);
                hintText.Text = job.UsedHint ? challenge.Hint ?? "" : "";
                if (job.UsedHint && challenge.VisualModel is { Type: "ratio_table", ColumnLabels: { } labels, Rows: { } rows })
                {
                    hintText.Text += "\n" + string.Join("   |   ", labels) + "\n" +
                        string.Join("\n", rows.Select(row => string.Join("   |   ", row)));
                }
                feedback.Text = job.Solved ? challenge.SuccessFeedback :
                    job.WrongAnswers > 0 ? challenge.RetryFeedback : "";
                if (displayedJob != job.JobRunId)
                {
                    numerator.Clear();
                    denominator.Text = "1";
                    displayedJob = job.JobRunId;
                    if (!job.Solved)
                    {
                        numerator.GrabFocus();
                    }
                }
                if (job.Solved)
                {
                    confirm.GrabFocus();
                }
            }
            else
            {
                displayedJob = null;
            }
        }

        bool Initialize()
        {
            try
            {
                initialized = store.InitializeAttempt(checkpoint, saved);
                if (!initialized)
                {
                    status.Text = "This attempt changed. Reopen it from mission selection.";
                }
                return initialized;
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                status.Text = "Progress could not be saved. Try again.";
                GD.PushError(error.Message);
                return false;
            }
        }

        void Run(ClinicCommand command)
        {
            var accepted = rules.TryApply(checkpoint, command, out var rejection);
            if (accepted is null)
            {
                status.Text = rejection ?? "This action is unavailable.";
                return;
            }
            if (!initialized && !Initialize())
            {
                return;
            }
            try
            {
                if (!store.AppendCommand(checkpoint, command, accepted))
                {
                    status.Text = "This attempt changed. Reopen it from mission selection.";
                    return;
                }
            }
            catch (Exception error) when (error is SqliteException or JsonException or InvalidDataException)
            {
                status.Text = "Progress could not be saved. Try again.";
                GD.PushError(error.Message);
                return;
            }

            GameplayAudio.AfterSave(this, checkpoint, accepted, command);
            checkpoint = accepted.Attempt;
            status.Text = "";
            Refresh();
            if (Progress() is { Question: null, IsComplete: false, DeadEnd: null })
            {
                siteSelect.GrabFocus();
            }
        }

        void Submit()
        {
            if (Progress().Question is not { } job)
            {
                return;
            }
            if (!int.TryParse(numerator.Text, out var n) || !int.TryParse(denominator.Text, out var d) || n < 0 || d <= 0)
            {
                status.Text = "Enter a non-negative numerator and a positive denominator.";
                return;
            }
            Run(new(ClinicCommandKind.SubmitExact, JobRunId: job.JobRunId, Numerator: n, Denominator: d));
        }

        void RunQuestion(ClinicCommandKind kind)
        {
            if (Progress().Question is { } job)
            {
                Run(new(kind, JobRunId: job.JobRunId));
            }
        }

        siteSelect.ItemSelected += _ =>
        {
            status.Text = "";
            RefreshChoices();
            RefreshPlan();
        };
        quantity.ValueChanged += _ => RefreshPlan();
        start.Pressed += () =>
        {
            int index = siteSelect.Selected;
            string siteId = power is not null ? power.Sites[index].SiteId : supply!.Shelters[index].SiteId;
            Run(new(power is not null ? ClinicCommandKind.AllocatePower : ClinicCommandKind.AssembleKits,
                SiteId: siteId, Quantity: (int)quantity.Value));
        };
        if (supply is not null)
        {
            deliver.Pressed += () =>
            {
                if (routeSelect.Selected >= 0)
                {
                    var route = routes[routeSelect.Selected];
                    Run(new(ClinicCommandKind.DeliverKits, SiteId: route.To, RouteId: route.Id, Quantity: (int)quantity.Value));
                }
            };
        }
        submit.Pressed += Submit;
        numerator.TextSubmitted += _ => denominator.GrabFocus();
        denominator.TextSubmitted += _ => Submit();
        hint.Pressed += () => RunQuestion(ClinicCommandKind.RequestHint);
        cancel.Pressed += () => RunQuestion(ClinicCommandKind.CancelCampaignJob);
        confirm.Pressed += () => RunQuestion(ClinicCommandKind.ConfirmCampaignJob);
        restart.Pressed += () =>
        {
            try
            {
                GodotMissionPacks.OpenMission(GetTree(), rules.Pack, mission, launch: Launch);
            }
            catch (Exception error) when (error is IOException or InvalidDataException)
            {
                status.Text = error.Message;
            }
        };
        back.Pressed += ReturnToBriefing;

        RefreshChoices();
        Initialize();
        Refresh();
        if (controls.Visible)
        {
            siteSelect.GrabFocus();
        }
    }

    private void ReturnToBriefing() => GodotMissionPacks.ReturnFromMission(GetTree(), Launch);

    private static string[] BuildRows(PackMission mission)
    {
        var rows = Array.ConvertAll(mission.Tiles, row => row.ToCharArray());
        foreach (var entry in mission.Routes.SelectMany(route => route.Cells))
        {
            rows[entry.Y][entry.X] = 'o';
        }
        foreach (var site in mission.Sites)
        {
            var marker = site.Id == "depot" ? "D" : mission.Power is { } power
                ? power.Sites.Single(target => target.SiteId == site.Id).Marker
                : mission.Supplies!.Shelters.Single(target => target.SiteId == site.Id).Marker;
            rows[site.Position.Y][site.Position.X] = marker[0];
        }
        return Array.ConvertAll(rows, row => new string(row));
    }

    private static Label AddLabel(Container parent, string text = "")
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        parent.AddChild(label);
        return label;
    }

    private static Button AddButton(Container parent, string text)
    {
        var button = new Button { Text = text };
        parent.AddChild(button);
        return button;
    }
}
