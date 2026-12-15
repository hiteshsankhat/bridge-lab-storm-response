#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Data.Sqlite;

public sealed record SavedClinicAttempt(
    string AttemptId,
    ClinicMissionSnapshot Snapshot,
    string RepairOutcome);

public sealed record ClinicHistoryEntry(
    SavedClinicAttempt Attempt,
    DateTimeOffset UpdatedAt);

public sealed class ClinicSaveStore
{
    public const string DatabasePath = "user://clinic-crossing.db";
    private readonly string _connectionString;

    public ClinicSaveStore(string databasePath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath
        }.ToString();
    }

    public void Save(SavedClinicAttempt attempt)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        EnsureTable(connection);

        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO clinic_attempts
                (attempt_id, snapshot_json, repair_outcome, is_complete, updated_at)
            VALUES ($id, $snapshot, $outcome, $complete, $updated)
            ON CONFLICT(attempt_id) DO UPDATE SET
                snapshot_json = excluded.snapshot_json,
                repair_outcome = excluded.repair_outcome,
                is_complete = excluded.is_complete,
                updated_at = excluded.updated_at;
            """;
        command.Parameters.AddWithValue("$id", attempt.AttemptId);
        command.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(attempt.Snapshot));
        command.Parameters.AddWithValue("$outcome", attempt.RepairOutcome);
        command.Parameters.AddWithValue("$complete",
            attempt.Snapshot.ClinicCrates == ClinicMissionState.RequiredCrates ? 1 : 0);
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    public SavedClinicAttempt? LoadLatestInProgress()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        EnsureTable(connection);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempt_id, snapshot_json, repair_outcome
            FROM clinic_attempts
            WHERE is_complete = 0
            ORDER BY updated_at DESC, rowid DESC
            LIMIT 1;
            """;

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return ReadAttempt(reader);
    }

    public IReadOnlyList<ClinicHistoryEntry> LoadRecentAttempts()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        EnsureTable(connection);

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempt_id, snapshot_json, repair_outcome, updated_at
            FROM clinic_attempts
            ORDER BY updated_at DESC, rowid DESC
            LIMIT 10;
            """;

        var entries = new List<ClinicHistoryEntry>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            entries.Add(new ClinicHistoryEntry(
                ReadAttempt(reader),
                DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(3))));
        }

        return entries;
    }

    private static SavedClinicAttempt ReadAttempt(SqliteDataReader reader)
    {
        var snapshot = JsonSerializer.Deserialize<ClinicMissionSnapshot>(reader.GetString(1))
            ?? throw new InvalidOperationException("The saved mission snapshot is empty.");

        return new SavedClinicAttempt(reader.GetString(0), snapshot, reader.GetString(2));
    }

    private static void EnsureTable(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS clinic_attempts (
                attempt_id TEXT PRIMARY KEY,
                snapshot_json TEXT NOT NULL,
                repair_outcome TEXT NOT NULL,
                is_complete INTEGER NOT NULL,
                updated_at INTEGER NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }
}
