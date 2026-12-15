#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using BridgeLab.Classroom;
using Microsoft.Data.Sqlite;

public sealed record SavedClinicAttempt(
    string AttemptId,
    ClinicMissionSnapshot Snapshot,
    string RepairOutcome)
{
    [JsonIgnore]
    public bool IsComplete => Snapshot.Campaign?.IsComplete ?? (Snapshot.ClinicCrates >= Snapshot.RequiredCrates);
}

public sealed record ClinicHistoryEntry(
    SavedClinicAttempt Attempt,
    DateTimeOffset UpdatedAt);

public sealed record ClinicCommandEntry(long Sequence, ClinicCommand Command, SavedClinicAttempt Checkpoint);

public sealed record ClinicReplayLog(
    SavedClinicAttempt Origin, IReadOnlyList<ClinicCommandEntry> Commands,
    IReadOnlyList<ClinicLearningEvent> LearningEvents, SavedClinicAttempt Latest);

public sealed class ClinicSaveStore
{
    public const string DatabasePath = "user://clinic-crossing.db";
    private readonly string _databasePath;

    public ClinicSaveStore(string databasePath)
    {
        _databasePath = databasePath;
    }

    public bool InitializeAttempt(SavedClinicAttempt origin, SavedClinicAttempt? previousSave)
    {
        using var connection = OpenWritable();
        using var transaction = connection.BeginTransaction(deferred: false);
        if (ReadOrigin(transaction, origin.AttemptId) is not null)
        {
            return true;
        }

        if (origin.Snapshot.CommandSequence != 0 ||
            !ClinicCommandRunner.Matches(previousSave, ReadLatest(transaction, origin.AttemptId)))
        {
            return false;
        }

        using var insert = CreateCommand(transaction, origin.AttemptId,
            "INSERT INTO clinic_replay_origins (attempt_id, checkpoint_json) VALUES ($id, $checkpoint);");
        insert.Parameters.AddWithValue("$checkpoint", JsonSerializer.Serialize(origin));
        insert.ExecuteNonQuery();
        InsertLearningEvent(transaction, origin.AttemptId, ClinicLearningEvent.FromOrigin(origin));
        ClassroomOutbox.Append(transaction, origin, null, []);
        WriteSnapshot(transaction, origin);
        transaction.Commit();
        return true;
    }

    public bool AppendCommand(SavedClinicAttempt previous, ClinicCommand command, AcceptedClinicCommand accepted)
    {
        var attempt = accepted.Attempt;
        var id = attempt.AttemptId;
        var sequence = attempt.Snapshot.CommandSequence;
        if (id != previous.AttemptId || sequence != previous.Snapshot.CommandSequence + 1)
        {
            throw new ArgumentException("The accepted command must advance the same attempt by one command.", nameof(accepted));
        }

        using var connection = Open(SqliteOpenMode.ReadWrite);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var origin = CreateCommand(transaction, id, "SELECT 1 FROM clinic_replay_origins WHERE attempt_id = $id;");
        if (origin.ExecuteScalar() is null ||
            !ClinicCommandRunner.Matches(previous, ReadLatest(transaction, id)))
        {
            return false;
        }

        using var insert = CreateCommand(transaction, id, """
            INSERT INTO clinic_commands (attempt_id, command_sequence, command_json, checkpoint_json)
            VALUES ($id, $sequence, $command, $checkpoint);
            """);
        insert.Parameters.AddWithValue("$sequence", sequence);
        insert.Parameters.AddWithValue("$command", JsonSerializer.Serialize(command));
        insert.Parameters.AddWithValue("$checkpoint", JsonSerializer.Serialize(attempt));
        insert.ExecuteNonQuery();

        if (accepted.Learning.Count > 0)
        {
            using var getSequence = CreateCommand(transaction, id,
                "SELECT MAX(event_sequence) FROM clinic_learning_events WHERE attempt_id = $id;");
            if (getSequence.ExecuteScalar() is not long eventSequence)
            {
                throw new InvalidDataException("Missing attempt learning event.");
            }
            foreach (var update in accepted.Learning)
            {
                InsertLearningEvent(transaction, id, ClinicLearningEvent.Create(id, ++eventSequence, sequence, update));
            }
        }

        ClassroomOutbox.Append(transaction, attempt, previous, accepted.Learning);
        WriteSnapshot(transaction, attempt);
        transaction.Commit();
        return true;
    }

    public IReadOnlyList<LearningBatch> PendingClassroomEvents()
    {
        using var connection = OpenWritable();
        return ClassroomOutbox.Pending(connection);
    }

    public bool HasPendingClassroomEvents(string attemptId)
    {
        using var connection = Open(SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM classroom_outbox WHERE attempt_id=$attempt)";
        command.Parameters.AddWithValue("$attempt", attemptId);
        return (long)command.ExecuteScalar()! != 0;
    }

    public void AcknowledgeClassroomEvents(string attemptId, IEnumerable<string> ids)
    {
        using var connection = OpenWritable();
        ClassroomOutbox.Acknowledge(connection, attemptId, ids);
    }

    public ClinicReplayLog LoadReplay(string attemptId)
    {
        using var connection = Open(SqliteOpenMode.ReadOnly);
        using var transaction = connection.BeginTransaction(deferred: true);
        using var schema = CreateCommand(transaction, attemptId, """
            SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'clinic_replay_origins';
            """);
        var origin = (schema.ExecuteScalar() is null ? null : ReadOrigin(transaction, attemptId))
            ?? throw new InvalidDataException($"Attempt '{attemptId}' has no replay starting checkpoint.");
        var latest = ReadLatest(transaction, attemptId)
            ?? throw new InvalidDataException($"Attempt '{attemptId}' has no latest snapshot.");

        List<ClinicCommandEntry> commands = [];
        using (var query = CreateCommand(transaction, attemptId, """
            SELECT command_sequence, command_json, checkpoint_json FROM clinic_commands
            WHERE attempt_id = $id ORDER BY command_sequence;
            """))
        using (var reader = query.ExecuteReader())
        {
            while (reader.Read())
            {
                commands.Add(new ClinicCommandEntry(reader.GetInt64(0), ReadJson<ClinicCommand>(reader.GetString(1)),
                    ReadJson<SavedClinicAttempt>(reader.GetString(2))));
            }
        }

        List<ClinicLearningEvent> events = [];
        using (var query = CreateCommand(transaction, attemptId, """
            SELECT event_id, event_sequence, command_sequence, update_json FROM clinic_learning_events
            WHERE attempt_id = $id ORDER BY event_sequence;
            """))
        using (var reader = query.ExecuteReader())
        {
            while (reader.Read())
            {
                events.Add(new ClinicLearningEvent(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2),
                    ReadJson<ClinicLearningUpdate>(reader.GetString(3))));
            }
        }

        return new ClinicReplayLog(origin, commands, events, latest);
    }

    private static SavedClinicAttempt? ReadOrigin(SqliteTransaction transaction, string attemptId)
    {
        using var command = CreateCommand(transaction, attemptId,
            "SELECT checkpoint_json FROM clinic_replay_origins WHERE attempt_id = $id;");
        return command.ExecuteScalar() is string checkpoint ? ReadJson<SavedClinicAttempt>(checkpoint) : null;
    }

    private static SavedClinicAttempt? ReadLatest(SqliteTransaction transaction, string attemptId)
    {
        using var command = CreateCommand(transaction, attemptId, """
            SELECT attempt_id, snapshot_json, repair_outcome FROM clinic_attempts WHERE attempt_id = $id;
            """);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadAttempt(reader) : null;
    }

    private static void InsertLearningEvent(SqliteTransaction transaction, string attemptId, ClinicLearningEvent learning)
    {
        using var command = CreateCommand(transaction, attemptId, """
            INSERT INTO clinic_learning_events (attempt_id, event_sequence, event_id, command_sequence, update_json)
            VALUES ($id, $event_sequence, $event_id, $command_sequence, $update);
            """);
        command.Parameters.AddWithValue("$event_sequence", learning.Sequence);
        command.Parameters.AddWithValue("$event_id", learning.EventId);
        command.Parameters.AddWithValue("$command_sequence", learning.CommandSequence);
        command.Parameters.AddWithValue("$update", JsonSerializer.Serialize(learning.Update));
        command.ExecuteNonQuery();
    }

    private static void WriteSnapshot(SqliteTransaction transaction, SavedClinicAttempt attempt)
    {
        using var command = CreateCommand(transaction, attempt.AttemptId, """
            INSERT INTO clinic_attempts
                (attempt_id, snapshot_json, repair_outcome, is_complete, updated_at)
            VALUES ($id, $snapshot, $outcome, $complete, $updated)
            ON CONFLICT(attempt_id) DO UPDATE SET
                snapshot_json = excluded.snapshot_json,
                repair_outcome = excluded.repair_outcome,
                is_complete = excluded.is_complete,
                updated_at = excluded.updated_at;
            """);
        command.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(attempt.Snapshot));
        command.Parameters.AddWithValue("$outcome", attempt.RepairOutcome);
        command.Parameters.AddWithValue("$complete", attempt.IsComplete ? 1 : 0);
        command.Parameters.AddWithValue("$updated", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    public SavedClinicAttempt? LoadLatestInProgress(MissionPackReference? mission = null, Guid? assignmentId = null)
    {
        using var connection = OpenWritable();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempt_id, snapshot_json, repair_outcome
            FROM clinic_attempts
            WHERE is_complete = 0
              AND ($assignment IS NULL OR json_extract(snapshot_json, '$.Metadata.AssignmentId') = $assignment)
              AND ($pack IS NULL OR COALESCE(json_extract(snapshot_json, '$.Metadata.PackId'), 'bridge-lab-core') = $pack)
              AND ($mission IS NULL OR COALESCE(json_extract(snapshot_json, '$.Metadata.MissionId'), 'clinic-crossing') = $mission)
            ORDER BY updated_at DESC, rowid DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$assignment", (object?)assignmentId?.ToString() ?? DBNull.Value);
        command.Parameters.AddWithValue("$pack", (object?)mission?.PackId ?? DBNull.Value);
        command.Parameters.AddWithValue("$mission", (object?)mission?.MissionId ?? DBNull.Value);

        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return ReadAttempt(reader);
    }

    public HashSet<(string PackId, string MissionId)> LoadCompletedMissions()
    {
        using var connection = OpenWritable();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT COALESCE(json_extract(snapshot_json, '$.Metadata.PackId'), 'bridge-lab-core'),
                COALESCE(json_extract(snapshot_json, '$.Metadata.MissionId'), 'clinic-crossing')
            FROM clinic_attempts WHERE is_complete = 1;
            """;
        using var reader = command.ExecuteReader();
        HashSet<(string PackId, string MissionId)> completed = [];
        while (reader.Read())
        {
            completed.Add((reader.GetString(0), reader.GetString(1)));
        }
        return completed;
    }

    public IReadOnlyList<ClinicHistoryEntry> LoadRecentAttempts(bool completedOnly = false)
    {
        using var connection = OpenWritable();

        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempt_id, snapshot_json, repair_outcome, updated_at
            FROM clinic_attempts
            WHERE $completed = 0 OR is_complete = 1
            ORDER BY updated_at DESC, rowid DESC
            LIMIT 10;
            """;
        command.Parameters.AddWithValue("$completed", completedOnly ? 1 : 0);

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
        var snapshot = ReadJson<ClinicMissionSnapshot>(reader.GetString(1));
        return new SavedClinicAttempt(reader.GetString(0), snapshot, reader.GetString(2));
    }

    private static T ReadJson<T>(string json) => JsonSerializer.Deserialize<T>(json)
        ?? throw new InvalidDataException($"The saved {typeof(T).Name} is empty.");

    private static SqliteCommand CreateCommand(SqliteTransaction transaction, string attemptId, string sql)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.Parameters.AddWithValue("$id", attemptId);
        return command;
    }

    private SqliteConnection Open(SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = mode,
            Pooling = false
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private SqliteConnection OpenWritable()
    {
        var connection = Open(SqliteOpenMode.ReadWriteCreate);
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS clinic_attempts (
                attempt_id TEXT PRIMARY KEY,
                snapshot_json TEXT NOT NULL,
                repair_outcome TEXT NOT NULL,
                is_complete INTEGER NOT NULL,
                updated_at INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS clinic_replay_origins (
                attempt_id TEXT PRIMARY KEY,
                checkpoint_json TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS clinic_commands (
                attempt_id TEXT NOT NULL,
                command_sequence INTEGER NOT NULL,
                command_json TEXT NOT NULL,
                checkpoint_json TEXT NOT NULL,
                PRIMARY KEY (attempt_id, command_sequence)
            );
            CREATE TABLE IF NOT EXISTS clinic_learning_events (
                attempt_id TEXT NOT NULL,
                event_sequence INTEGER NOT NULL,
                event_id TEXT NOT NULL UNIQUE,
                command_sequence INTEGER NOT NULL,
                update_json TEXT NOT NULL,
                PRIMARY KEY (attempt_id, event_sequence)
            );
            """;
        command.CommandText += ClassroomOutbox.Schema;
        try
        {
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
