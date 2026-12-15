#nullable enable

using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Godot;
using Microsoft.Data.Sqlite;

public partial class ClassroomSync : Node
{
    private bool _busy;

    public override void _Ready()
    {
        var timer = new Timer { WaitTime = 5, Autostart = true };
        timer.Timeout += Sync;
        AddChild(timer);
        Sync();
    }

    public static void ShowAttemptStatus(Container parent, ClinicSaveStore store, string attemptId)
    {
        var label = new Label { Text = "Results waiting to sync", Visible = false };
        parent.AddChild(label);
        var update = new Timer { WaitTime = 1, Autostart = true };
        label.AddChild(update);
        update.Timeout += () =>
        {
            try
            {
                label.Visible = store.HasPendingClassroomEvents(attemptId);
            }
            catch (SqliteException)
            {
                label.Visible = false;
            }
        };
    }

    private async void Sync()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            if (ClassroomClient.LoadSession() is { } session)
                await ClassroomClient.SyncAsync(session);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or IOException or
            JsonException or SqliteException or InvalidDataException or UnauthorizedAccessException)
        {
            // A pending batch remains intact across connection loss and application restarts.
        }
        finally
        {
            _busy = false;
        }
    }
}
