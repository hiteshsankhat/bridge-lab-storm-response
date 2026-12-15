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
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var page = new MarginContainer();
        page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string edge in new[] { "left", "right", "top", "bottom" })
            page.AddThemeConstantOverride($"margin_{edge}", 24);
        AddChild(page);
        var scroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        page.AddChild(scroll);
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(content);

        var heading = new Label { Text = "Classroom" };
        heading.AddThemeFontSizeOverride("font_size", 30);
        content.AddChild(heading);
        var status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(200, 0) };
        content.AddChild(status);
        var syncStatus = new Label();
        content.AddChild(syncStatus);
        var pane = new VBoxContainer();
        content.AddChild(pane);
        var back = new Button { Text = "Mission selection" };
        content.AddChild(back);
        back.Pressed += () => GetTree().ChangeSceneToFile(GodotMissionPacks.BriefingPath);

        var timer = new Timer { WaitTime = 2, Autostart = true };
        AddChild(timer);
        bool busy = false;
        ClassroomSession? session = null;

        void ReportPending()
        {
            if (!busy && session is not null)
            {
                try
                {
                    bool pending = ClassroomClient.Store(session).PendingClassroomEvents().Count > 0;
                    syncStatus.Text = pending ? "Results waiting to sync. Reconnect to upload them." : "No results waiting to sync.";
                }
                catch (SqliteException)
                {
                    syncStatus.Text = "Could not read local sync status.";
                }
            }
        }

        void ShowAssignments(Assignment[] assignments)
        {
            foreach (Node child in pane.GetChildren())
            {
                pane.RemoveChild(child);
                child.QueueFree();
            }
            if (session is not { } joined)
                return;

            heading.Text = $"{joined.Member.Classroom} · {joined.Member.Alias}";
            var refresh = AddButton(pane, "Refresh and download assignments");
            Press(refresh, async () =>
            {
                var updated = await ClassroomClient.RefreshAsync(joined);
                if (IsInsideTree())
                    ShowAssignments(updated);
            });
            if (assignments.Length == 0)
                pane.AddChild(new Label { Text = "No downloaded assignments." });

            foreach (var assignment in assignments)
            {
                var row = new HFlowContainer();
                pane.AddChild(row);
                row.AddChild(new Label { Text = $"{assignment.Title} · v{assignment.PackVersion}" });
                var reference = new MissionPackReference(assignment.PackId, assignment.PackVersion, assignment.MissionId);
                var saved = ClassroomClient.Store(joined).LoadLatestInProgress(reference, assignment.Id);
                void Open(SavedClinicAttempt? attempt)
                {
                    var pack = ClassroomClient.LoadPack(joined, assignment);
                    GodotMissionPacks.OpenMission(GetTree(), pack, MissionPackLoader.GetMission(pack, assignment.MissionId),
                        attempt, new MissionLaunch(ClassroomClient.Database(joined), AssignmentId: assignment.Id));
                }

                Press(AddButton(row, "Start"), () => { Open(null); return Task.CompletedTask; });
                if (saved is not null)
                    Press(AddButton(row, "Resume"), () => { Open(saved); return Task.CompletedTask; });
            }
            refresh.GrabFocus();
        }

        void Press(Button button, Func<Task> action) => button.Pressed += async () =>
        {
            if (busy)
                return;
            busy = true;
            pane.ProcessMode = ProcessModeEnum.Disabled;
            try
            {
                await action();
                if (IsInsideTree())
                    status.Text = "";
            }
            catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or
                JsonException or SqliteException or InvalidDataException or UnauthorizedAccessException)
            {
                if (IsInsideTree())
                    status.Text = error is HttpRequestException or OperationCanceledException
                        ? "The classroom service is unavailable. Downloaded assignments are ready offline." : error.Message;
            }
            finally
            {
                if (IsInsideTree())
                    pane.ProcessMode = ProcessModeEnum.Inherit;
                busy = false;
            }
        };

        timer.Timeout += ReportPending;
        try
        {
            session = ClassroomClient.LoadSession();
            if (session is not null)
            {
                ShowAssignments(ClassroomClient.CachedAssignments(session));
                ReportPending();
                return;
            }
        }
        catch (Exception error) when (error is IOException or JsonException or SqliteException or UnauthorizedAccessException)
        {
            status.Text = "Could not read the saved classroom session.";
        }

        var address = AddField(pane, "Classroom service address", "http://127.0.0.1:5080");
        var code = AddField(pane, "Join code", "", 64);
        var alias = AddField(pane, "Classroom alias", "", 32);
        Press(AddButton(pane, "Join class"), async () =>
        {
            if (string.IsNullOrWhiteSpace(code.Text) || string.IsNullOrWhiteSpace(alias.Text))
                throw new InvalidDataException("Enter both a join code and an alias.");
            session = await ClassroomClient.JoinAsync(address.Text, code.Text, alias.Text);
            if (IsInsideTree())
            {
                ShowAssignments([]);
                var assignments = await ClassroomClient.RefreshAsync(session);
                if (IsInsideTree())
                    ShowAssignments(assignments);
            }
        });
        code.GrabFocus();
    }

    private static LineEdit AddField(Container parent, string label, string text, int limit = 200)
    {
        parent.AddChild(new Label { Text = label });
        var field = new LineEdit { Text = text, PlaceholderText = label, MaxLength = limit };
        parent.AddChild(field);
        return field;
    }

    private static Button AddButton(Container parent, string text)
    {
        var button = new Button { Text = text };
        parent.AddChild(button);
        return button;
    }
}
