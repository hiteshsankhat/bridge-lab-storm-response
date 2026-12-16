#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using BridgeLab.Classroom;
using Godot;
using Microsoft.Data.Sqlite;

public partial class ClassroomMenu : Control
{
    public override void _Ready()
    {
        var page = MenuPage.Mount(this, "Classroom");
        var enrollment = MenuPage.AddCard(page.Body);
        MenuPage.AddText(enrollment, "Join a classroom", "SectionTitle");
        var address = AddField(enrollment, "Classroom service address", "https://…", "http://127.0.0.1:5080");
        var credentials = new HFlowContainer();
        enrollment.AddChild(credentials);
        var code = AddField(credentials, "Join code", "Code from your teacher", limit: 64);
        var alias = AddField(credentials, "Classroom alias", "Name shown to your teacher", limit: 32);
        var join = MenuPage.AddAction(enrollment, "Join class", primary: true);
        join.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;

        var dashboard = new VBoxContainer { Visible = false };
        page.Body.AddChild(dashboard);
        var summary = new HFlowContainer();
        dashboard.AddChild(summary);
        var membership = MenuPage.AddCard(summary, minimumWidth: 240);
        var classroom = MenuPage.AddText(membership, "", "SectionTitle");
        var learner = MenuPage.AddText(membership, "", "Subheading");
        var syncCard = MenuPage.AddCard(summary, "MetricCard", minimumWidth: 235);
        MenuPage.AddText(syncCard, "Results sync", "MetricLabel");
        var syncStatus = MenuPage.AddText(syncCard, "Checking local results…", "Muted");

        var assignmentsBar = new HFlowContainer();
        dashboard.AddChild(assignmentsBar);
        MenuPage.AddText(assignmentsBar, "Downloaded assignments", "SectionTitle");
        var refresh = MenuPage.AddAction(assignmentsBar, "Refresh assignments");
        var assignmentsList = new VBoxContainer();
        dashboard.AddChild(assignmentsList);

        var timer = new Timer { WaitTime = 2, Autostart = true };
        AddChild(timer);
        bool busy = false;
        ClassroomSession? session = null;

        void ReportPending()
        {
            if (session is null)
                return;

            try
            {
                bool pending = ClassroomClient.Store(session).PendingClassroomEvents().Count > 0;
                syncStatus.Text = pending ? "Results waiting to sync. Reconnect to upload them." : "No results waiting to sync.";
            }
            catch (Exception error) when (error is SqliteException or IOException or UnauthorizedAccessException)
            {
                syncStatus.Text = "Could not read local sync status.";
            }
        }

        void ShowClassroom(ClassroomSession joined)
        {
            enrollment.GetParent<PanelContainer>().Hide();
            classroom.Text = joined.Member.Classroom;
            learner.Text = $"Signed in as {joined.Member.Alias}";
            dashboard.Show();
            ReportPending();
        }

        void ShowAssignments(ClassroomSession joined, Assignment[] assignments)
        {
            var store = ClassroomClient.Store(joined);
            var entries = assignments.Select(assignment =>
            {
                var reference = new MissionPackReference(assignment.PackId, assignment.PackVersion, assignment.MissionId);
                return (Assignment: assignment, Saved: store.LoadLatestInProgress(reference, assignment.Id));
            }).ToArray();
            foreach (Node child in assignmentsList.GetChildren())
            {
                assignmentsList.RemoveChild(child);
                child.QueueFree();
            }

            if (entries.Length == 0)
            {
                var empty = MenuPage.AddCard(assignmentsList);
                MenuPage.AddText(empty, "No downloaded assignments yet", "MetricLabel");
                MenuPage.AddText(empty, "Refresh to check for assignments from your teacher.", "Muted");
            }

            foreach (var (assignment, saved) in entries)
            {
                var card = MenuPage.AddCard(assignmentsList);
                var row = new HFlowContainer();
                card.AddChild(row);
                var details = new VBoxContainer
                {
                    CustomMinimumSize = new Vector2(200, 0),
                    SizeFlagsHorizontal = SizeFlags.ExpandFill
                };
                details.AddThemeConstantOverride("separation", 2);
                row.AddChild(details);
                MenuPage.AddText(details, assignment.Title, "MetricLabel");
                string state = saved is null ? "Available offline" : "Saved attempt available";
                MenuPage.AddText(details, $"Pack version {assignment.PackVersion} · {state}", "Muted");

                Task Open(SavedClinicAttempt? attempt)
                {
                    var pack = ClassroomClient.LoadPack(joined, assignment);
                    GodotMissionPacks.OpenMission(GetTree(), pack, MissionPackLoader.GetMission(pack, assignment.MissionId),
                        attempt, new MissionLaunch(ClassroomClient.Database(joined), AssignmentId: assignment.Id));
                    return Task.CompletedTask;
                }

                var actions = new HBoxContainer();
                row.AddChild(actions);
                Press(MenuPage.AddAction(actions, "Start", primary: saved is null), "Opening assignment…", () => Open(null));
                if (saved is not null)
                    Press(MenuPage.AddAction(actions, "Resume", primary: true), "Opening saved attempt…", () => Open(saved));
            }
        }

        void Press(Button button, string progress, Func<Task> action) => button.Pressed += async () =>
        {
            if (busy)
                return;
            busy = true;
            page.Body.ProcessMode = ProcessModeEnum.Disabled;
            page.ShowStatus(progress);
            try
            {
                await action();
                if (IsInsideTree())
                    page.ShowStatus("");
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or
                JsonException or SqliteException or InvalidDataException or UnauthorizedAccessException)
            {
                if (IsInsideTree())
                {
                    string message = error is HttpRequestException or OperationCanceledException
                        ? session is null ? "Could not reach the classroom service. Check the address and try again."
                            : "The classroom service is unavailable. You can still open downloaded assignments."
                        : error.Message;
                    page.ShowStatus(message, warning: true);
                }
            }
            finally
            {
                if (IsInsideTree())
                {
                    page.Body.ProcessMode = ProcessModeEnum.Inherit;
                    if (GetViewport().GuiGetFocusOwner() != page.Back)
                        (button.IsVisibleInTree() ? button : refresh).GrabFocus();
                }
                busy = false;
            }
        };

        async Task RefreshAssignments(ClassroomSession joined)
        {
            var assignments = await ClassroomClient.RefreshAsync(joined);
            if (IsInsideTree())
                ShowAssignments(joined, assignments);
        }

        timer.Timeout += ReportPending;
        Press(refresh, "Checking for assignments…", () => RefreshAssignments(session!));
        Press(join, "Joining classroom…", async () =>
        {
            if (string.IsNullOrWhiteSpace(code.Text) || string.IsNullOrWhiteSpace(alias.Text))
                throw new InvalidDataException("Enter both a join code and an alias.");
            session = await ClassroomClient.JoinAsync(address.Text, code.Text, alias.Text);
            if (IsInsideTree())
            {
                ShowClassroom(session);
                ShowAssignments(session, []);
                page.ShowStatus("Downloading assignments…");
                await RefreshAssignments(session);
            }
        });

        try
        {
            session = ClassroomClient.LoadSession();
            if (session is { } joined)
            {
                ShowClassroom(joined);
                ShowAssignments(joined, ClassroomClient.CachedAssignments(joined));
            }
        }
        catch (Exception error) when (error is IOException or JsonException or SqliteException or UnauthorizedAccessException)
        {
            page.ShowStatus(session is null ? "Could not read the saved classroom session." :
                "Could not read downloaded assignments. Refresh to try again.", warning: true);
        }
        if (session is null)
            code.GrabFocus();
        else
            refresh.GrabFocus();
    }

    private static LineEdit AddField(Container parent, string label, string placeholder, string text = "", int limit = 200)
    {
        var column = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(220, 0),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        column.AddThemeConstantOverride("separation", 4);
        parent.AddChild(column);
        MenuPage.AddText(column, label, "MetricLabel");
        var field = new LineEdit
        {
            CustomMinimumSize = new Vector2(0, 42),
            Text = text,
            PlaceholderText = placeholder,
            MaxLength = limit
        };
        column.AddChild(field);
        return field;
    }
}
