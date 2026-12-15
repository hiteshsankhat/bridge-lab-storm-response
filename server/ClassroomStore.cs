using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace BridgeLab.Classroom;

public sealed record Membership(Guid Id, Guid ClassroomId);
public sealed record ClassroomInfo(Guid Id, string Name, string JoinCode);
public sealed record CompletionRow(Guid AssignmentId, string Alias, bool Complete);
public sealed record SkillRow(string Skill, long Independent, long Supported);
public sealed record MisconceptionRow(string Tag, long Count);

public sealed partial class ClassroomStore(NpgsqlDataSource source, PublishedPacks packs)
{
    public async Task MigrateAsync(CancellationToken ct = default)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var schema = Command(connection, """
            SELECT pg_advisory_xact_lock(60200531);
            CREATE TABLE IF NOT EXISTS classroom_migrations (name text PRIMARY KEY);
            """, transaction);
        await schema.ExecuteNonQueryAsync(ct);

        var assembly = typeof(ClassroomStore).Assembly;
        foreach (string name in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".sql")).Order(StringComparer.Ordinal))
        {
            await using var check = Command(connection, "SELECT 1 FROM classroom_migrations WHERE name=@name", transaction, ("name", name));
            if (await check.ExecuteScalarAsync(ct) is not null)
                continue;

            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            string sql = await reader.ReadToEndAsync(ct);
            await using var migrate = Command(connection, sql, transaction);
            await migrate.ExecuteNonQueryAsync(ct);
            await using var mark = Command(connection, "INSERT INTO classroom_migrations VALUES (@name)", transaction, ("name", name));
            await mark.ExecuteNonQueryAsync(ct);
        }
        await transaction.CommitAsync(ct);
    }

    public async Task SeedTeacherAsync(string username, string password, string code, CancellationToken ct = default)
    {
        var hasher = new PasswordHasher<string>();
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var teacher = Command(connection, """
            INSERT INTO teachers (id, username, password_hash) VALUES (@id, @username, @hash)
            ON CONFLICT (username) DO NOTHING
            """, transaction, ("id", Guid.NewGuid()), ("username", username), ("hash", hasher.HashPassword(username, password)));
        await teacher.ExecuteNonQueryAsync(ct);
        await using var classroom = Command(connection, """
            INSERT INTO classrooms (id, teacher_id, name, join_code)
            SELECT @id, id, 'Bridge Lab Demo', @code FROM teachers WHERE username=@username
            ON CONFLICT (join_code) DO NOTHING
            """, transaction, ("id", Guid.NewGuid()), ("username", username), ("code", NormalizeCode(code)));
        await classroom.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<Guid?> SignInAsync(string username, string password, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = Command(connection, "SELECT id,password_hash FROM teachers WHERE username=@name",
            null, ("name", username));
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct) ||
            new PasswordHasher<string>().VerifyHashedPassword(username, reader.GetString(1), password) == PasswordVerificationResult.Failed)
            return null;

        return reader.GetGuid(0);
    }

    public async Task<Enrollment?> EnrollAsync(EnrollmentRequest request, CancellationToken ct)
    {
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Guid id = Guid.NewGuid();
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = Command(connection, """
            WITH joined AS (
                INSERT INTO memberships (id,classroom_id,alias,token_hash)
                SELECT @id,id,@alias,@token FROM classrooms WHERE join_code=@code
                RETURNING classroom_id
            )
            SELECT classrooms.name FROM classrooms JOIN joined ON joined.classroom_id=classrooms.id
            """, null, ("id", id), ("alias", request.Alias.Trim()), ("token", Hash(token)), ("code", NormalizeCode(request.Code)));
        return await command.ExecuteScalarAsync(ct) is string classroom
            ? new Enrollment(id, classroom, request.Alias.Trim(), token) : null;
    }

    public async Task<Membership?> AuthenticateAsync(HttpRequest request, CancellationToken ct)
    {
        string authorization = request.Headers.Authorization.ToString();
        const string prefix = "Bearer ";
        if (!authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
            authorization.Length != prefix.Length + 64)
            return null;

        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = Command(connection, "SELECT id,classroom_id FROM memberships WHERE token_hash=@token",
            null, ("token", Hash(authorization[prefix.Length..])));
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? new Membership(reader.GetGuid(0), reader.GetGuid(1)) : null;
    }

    public Task<List<Assignment>> AssignmentsAsync(Guid classroom, CancellationToken ct) =>
        QueryAsync("""
            SELECT id,mission_id,pack_id,pack_version FROM assignments
            WHERE classroom_id=@classroom ORDER BY id
            """, classroom, reader =>
        {
            string mission = reader.GetString(1);
            string pack = reader.GetString(2);
            int version = reader.GetInt32(3);
            return new Assignment(reader.GetGuid(0), packs.Find(pack, version, mission)?.Title ?? mission, mission, pack, version);
        }, ct);

    public Task<List<ClassroomInfo>> ClassroomsAsync(Guid teacher, CancellationToken ct) =>
        QueryAsync("SELECT id,name,join_code FROM classrooms WHERE teacher_id=@classroom ORDER BY name", teacher,
            reader => new ClassroomInfo(reader.GetGuid(0), reader.GetString(1), reader.GetString(2)), ct);

    public async Task<bool> AssignAsync(Guid teacher, Guid classroom, string packId, int version, string missionId, CancellationToken ct)
    {
        if (packs.Find(packId, version, missionId) is null)
            return false;

        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = Command(connection, """
            INSERT INTO assignments (id,classroom_id,mission_id,pack_id,pack_version)
            SELECT @id,id,@mission,@pack,@version FROM classrooms WHERE id=@classroom AND teacher_id=@teacher
            ON CONFLICT (classroom_id, mission_id, pack_id, pack_version) DO NOTHING
            """, null, ("id", Guid.NewGuid()), ("mission", missionId), ("pack", packId), ("version", version),
            ("classroom", classroom), ("teacher", teacher));
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    public Task<List<CompletionRow>> CompletionsAsync(Guid classroom, CancellationToken ct) =>
        QueryAsync("""
            SELECT a.id,m.alias,EXISTS (SELECT 1 FROM attempts t WHERE t.assignment_id=a.id AND t.membership_id=m.id AND t.completed)
            FROM assignments a JOIN memberships m ON m.classroom_id=a.classroom_id
            WHERE a.classroom_id=@classroom ORDER BY m.alias, m.id
            """, classroom, row => new CompletionRow(row.GetGuid(0), row.GetString(1), row.GetBoolean(2)), ct);

    public async Task<List<SkillRow>> SkillsAsync(Guid classroom, CancellationToken ct)
    {
        var results = await QueryAsync("""
            SELECT a.pack_id,a.pack_version,e.challenge_id,e.outcome
            FROM learning_events e JOIN attempts t ON t.id=e.attempt_id
            JOIN assignments a ON a.id=t.assignment_id
            WHERE a.classroom_id=@classroom AND e.kind='job_outcome'
            """, classroom,
            row => (Pack: row.GetString(0), Version: row.GetInt32(1), Challenge: row.GetString(2), Outcome: row.GetString(3)), ct);
        return results.GroupBy(row => packs.Get(row.Pack, row.Version).Challenges.Single(q => q.Id == row.Challenge).SkillId)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new SkillRow(group.Key, group.LongCount(row => row.Outcome == "Independent"),
                group.LongCount(row => row.Outcome == "Supported"))).ToList();
    }

    public Task<List<MisconceptionRow>> MisconceptionsAsync(Guid classroom, CancellationToken ct) =>
        QueryAsync("""
            SELECT e.misconception_id,count(*)
            FROM learning_events e JOIN attempts t ON t.id=e.attempt_id
            JOIN assignments a ON a.id=t.assignment_id
            WHERE a.classroom_id=@classroom AND e.kind='misconception'
            GROUP BY e.misconception_id ORDER BY count(*) DESC, e.misconception_id LIMIT 10
            """, classroom, row => new MisconceptionRow(row.GetString(0), row.GetInt64(1)), ct);

    private async Task<List<T>> QueryAsync<T>(string sql, Guid id, Func<NpgsqlDataReader, T> read, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var command = Command(connection, sql, null, ("classroom", id));
        await using var reader = await command.ExecuteReaderAsync(ct);
        List<T> result = [];
        while (await reader.ReadAsync(ct))
            result.Add(read(reader));
        return result;
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, NpgsqlTransaction? transaction,
        params (string Name, object Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
}
