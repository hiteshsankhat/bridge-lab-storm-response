using Npgsql;
using NpgsqlTypes;

namespace BridgeLab.Classroom;

public sealed partial class ClassroomStore
{
    public async Task<IResult> IngestAsync(Membership membership, LearningBatch batch, CancellationToken ct)
    {
        if (!Guid.TryParseExact(batch.AttemptId, "N", out _) || batch.Events is not { Length: > 0 and <= 64 })
            return Results.BadRequest("Provide a valid attempt and 1–64 events.");

        var assignment = (await AssignmentsAsync(membership.ClassroomId, ct)).FirstOrDefault(row => row.Id == batch.AssignmentId);
        if (assignment is null)
            return Results.NotFound();

        var pack = packs.Get(assignment.PackId, assignment.PackVersion);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using (var claim = Command(connection, "SELECT pg_advisory_xact_lock(hashtextextended(@id, 0))",
            transaction, ("id", batch.AttemptId)))
            await claim.ExecuteNonQueryAsync(ct);

        Guid? owner = null;
        Guid? savedAssignment = null;
        bool complete = false;
        await using (var query = Command(connection, "SELECT membership_id,assignment_id,completed FROM attempts WHERE id=@id",
            transaction, ("id", batch.AttemptId)))
        await using (var row = await query.ExecuteReaderAsync(ct))
        {
            if (await row.ReadAsync(ct))
            {
                owner = row.GetGuid(0);
                savedAssignment = row.GetGuid(1);
                complete = row.GetBoolean(2);
            }
        }
        if (owner is not null && (owner != membership.Id || savedAssignment != assignment.Id))
            return Results.NotFound();

        await using var last = Command(connection, "SELECT COALESCE(MAX(sequence),0) FROM learning_events WHERE attempt_id=@id",
            transaction, ("id", batch.AttemptId));
        long expected = (long)(await last.ExecuteScalarAsync(ct))! + 1;
        var firstExpected = expected;
        var acknowledged = new List<string>();
        foreach (var item in batch.Events)
        {
            if (item is null || !IsValidEvent(item, batch.AttemptId, pack))
                return Results.BadRequest("An event has invalid fields.");

            if (item.Sequence > expected)
                return Results.Conflict(new SequenceGap(firstExpected));

            if (item.Sequence < expected)
            {
                if (item != await LoadEventAsync(connection, transaction, batch.AttemptId, item.Sequence, ct))
                    return Results.Conflict("An event sequence was reused with different data.");

                acknowledged.Add(item.Id);
                continue;
            }

            if (complete)
                return Results.Conflict("The attempt is already complete.");
            if (item.Sequence == 1)
            {
                await using var start = Command(connection, """
                    INSERT INTO attempts (id,assignment_id,membership_id) VALUES (@id,@assignment,@member)
                    """, transaction, ("id", batch.AttemptId), ("assignment", assignment.Id), ("member", membership.Id));
                await start.ExecuteNonQueryAsync(ct);
            }

            try
            {
                await SaveEventAsync(connection, transaction, batch.AttemptId, item, ct);
            }
            catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                return Results.Conflict("The attempt already has an outcome for this job.");
            }

            if (item.Kind == LearningEvent.Completed)
            {
                await using var finish = Command(connection, "UPDATE attempts SET completed=true WHERE id=@id",
                    transaction, ("id", batch.AttemptId));
                await finish.ExecuteNonQueryAsync(ct);
                complete = true;
            }
            acknowledged.Add(item.Id);
            expected++;
        }

        await transaction.CommitAsync(ct);
        return Results.Ok(new LearningReceipt(acknowledged.ToArray()));
    }

    private static bool IsValidEvent(LearningEvent item, string attemptId, MissionPack pack)
    {
        if (item.Sequence <= 0 || item.Sequence == long.MaxValue ||
            item.Id != LearningEvent.StableId(attemptId, item.Sequence) ||
            (item.Sequence == 1) != (item.Kind == LearningEvent.Started))
            return false;

        if (item.Kind is LearningEvent.Started or LearningEvent.Completed)
            return item.JobRunId is null && item.ChallengeId is null && item.Outcome is null && item.MisconceptionId is null;

        if (item.JobRunId is not { Length: > 0 and <= 100 } || !item.JobRunId.StartsWith(attemptId + "-", StringComparison.Ordinal))
            return false;

        var challenge = pack.Challenges.FirstOrDefault(question => question.Id == item.ChallengeId);
        if (challenge is null)
            return false;

        return item.Kind switch
        {
            LearningEvent.JobOutcome => !challenge.PracticeOnly && (item.Outcome is "Independent" or "Supported")
                && item.MisconceptionId is null,
            LearningEvent.Misconception => item.Outcome is null && item.MisconceptionId is not null
                && challenge.Answer.Options.Any(option => option.MisconceptionId == item.MisconceptionId),
            _ => false
        };
    }

    private static async Task<LearningEvent?> LoadEventAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string attemptId, long sequence, CancellationToken ct)
    {
        await using var command = Command(connection, """
            SELECT id,kind,job_run_id,challenge_id,outcome,misconception_id FROM learning_events
            WHERE attempt_id=@attempt AND sequence=@sequence
            """, transaction, ("attempt", attemptId), ("sequence", sequence));
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? Optional(int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
        return await reader.ReadAsync(ct)
            ? new LearningEvent(reader.GetString(0), sequence, reader.GetString(1), Optional(2), Optional(3), Optional(4), Optional(5))
            : null;
    }

    private static async Task SaveEventAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        string attemptId, LearningEvent item, CancellationToken ct)
    {
        await using var command = Command(connection, """
            INSERT INTO learning_events (id,attempt_id,sequence,kind,job_run_id,challenge_id,outcome,misconception_id)
            VALUES (@id,@attempt,@sequence,@kind,@job,@challenge,@outcome,@tag)
            """, transaction, ("id", item.Id), ("attempt", attemptId), ("sequence", item.Sequence), ("kind", item.Kind));
        command.Parameters.Add("job", NpgsqlDbType.Text).Value = (object?)item.JobRunId ?? DBNull.Value;
        command.Parameters.Add("challenge", NpgsqlDbType.Text).Value = (object?)item.ChallengeId ?? DBNull.Value;
        command.Parameters.Add("outcome", NpgsqlDbType.Text).Value = (object?)item.Outcome ?? DBNull.Value;
        command.Parameters.Add("tag", NpgsqlDbType.Text).Value = (object?)item.MisconceptionId ?? DBNull.Value;
        await command.ExecuteNonQueryAsync(ct);
    }
}
