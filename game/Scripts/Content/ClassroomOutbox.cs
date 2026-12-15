#nullable enable

using System;
using System.Collections.Generic;
using System.Text.Json;
using BridgeLab.Classroom;
using Microsoft.Data.Sqlite;

internal static class ClassroomOutbox
{
    internal const string Schema = """
        CREATE TABLE IF NOT EXISTS classroom_outbox (
            attempt_id TEXT NOT NULL,
            assignment_id TEXT NOT NULL,
            sequence INTEGER NOT NULL,
            event_id TEXT NOT NULL UNIQUE,
            event_json TEXT NOT NULL,
            PRIMARY KEY (attempt_id, sequence)
        );
        CREATE TABLE IF NOT EXISTS classroom_sequences (
            attempt_id TEXT PRIMARY KEY,
            last_sequence INTEGER NOT NULL
        );
        """;

    public static void Append(SqliteTransaction transaction, SavedClinicAttempt attempt,
        SavedClinicAttempt? previous, IReadOnlyList<ClinicLearningUpdate> updates)
    {
        if (attempt.Snapshot.Metadata?.AssignmentId is not Guid assignment)
            return;

        var projected = new List<LearningEvent>();
        if (previous is null)
            projected.Add(new LearningEvent("", 0, LearningEvent.Started));
        foreach (var update in updates)
        {
            if (update.Kind == "job_closed" && update.Outcome is "Independent" or "Supported")
                projected.Add(new LearningEvent("", 0, LearningEvent.JobOutcome, update.JobRunId, update.ChallengeId, update.Outcome));

            if (update.Answer is { IsCorrect: false, MisconceptionId: { } tag })
                projected.Add(new LearningEvent("", 0, LearningEvent.Misconception, update.JobRunId, update.ChallengeId,
                    MisconceptionId: tag));
        }
        if (previous is { IsComplete: false } && attempt.IsComplete)
            projected.Add(new LearningEvent("", 0, LearningEvent.Completed));
        if (projected.Count == 0)
            return;

        using var advance = Create(transaction, """
            INSERT INTO classroom_sequences (attempt_id,last_sequence) VALUES ($attempt,$count)
            ON CONFLICT (attempt_id) DO UPDATE SET last_sequence=last_sequence+$count
            RETURNING last_sequence
            """, ("$attempt", attempt.AttemptId), ("$count", projected.Count));
        long sequence = (long)advance.ExecuteScalar()! - projected.Count;
        foreach (var item in projected)
        {
            sequence++;
            var entry = item with { Sequence = sequence, Id = LearningEvent.StableId(attempt.AttemptId, sequence) };
            using var insert = Create(transaction, """
                INSERT INTO classroom_outbox VALUES ($attempt,$assignment,$sequence,$id,$json)
                """, ("$attempt", attempt.AttemptId), ("$assignment", assignment.ToString()),
                ("$sequence", sequence), ("$id", entry.Id), ("$json", JsonSerializer.Serialize(entry)));
            insert.ExecuteNonQuery();
        }
    }

    public static IReadOnlyList<LearningBatch> Pending(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT attempt_id,assignment_id,event_json FROM (
                SELECT *, row_number() OVER (PARTITION BY attempt_id ORDER BY sequence) AS ordinal
                FROM classroom_outbox
            )
            WHERE ordinal <= 64 ORDER BY attempt_id,sequence
            """;
        using var reader = command.ExecuteReader();
        var results = new List<LearningBatch>();
        var events = new List<LearningEvent>();
        string? attempt = null;
        Guid assignment = default;
        while (reader.Read())
        {
            string id = reader.GetString(0);
            if (id != attempt)
            {
                if (attempt is not null)
                    results.Add(new LearningBatch(attempt, assignment, events.ToArray()));

                attempt = id;
                assignment = Guid.Parse(reader.GetString(1));
                events.Clear();
            }
            events.Add(JsonSerializer.Deserialize<LearningEvent>(reader.GetString(2))!);
        }
        if (attempt is not null)
            results.Add(new LearningBatch(attempt, assignment, events.ToArray()));
        return results;
    }

    public static void Acknowledge(SqliteConnection connection, string attempt, IEnumerable<string> eventIds)
    {
        using var transaction = connection.BeginTransaction();
        foreach (string id in eventIds)
        {
            using var delete = Create(transaction, "DELETE FROM classroom_outbox WHERE attempt_id=$attempt AND event_id=$id",
                ("$attempt", attempt), ("$id", id));
            delete.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private static SqliteCommand Create(SqliteTransaction transaction, string sql, params (string Name, object Value)[] parameters)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        return command;
    }
}
