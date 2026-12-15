#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using BridgeLab.Classroom;
using Godot;

public sealed record ClassroomSession(string Address, Enrollment Member);

public sealed class ClassroomClient
{
    private static readonly System.Net.Http.HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(6)
    };
    private static string Root => ProjectSettings.GlobalizePath("user://classroom");
    private static string SessionPath => Path.Combine(Root, "session.json");

    public static ClassroomSession? LoadSession() => File.Exists(SessionPath)
        ? JsonSerializer.Deserialize<ClassroomSession>(File.ReadAllText(SessionPath)) : null;

    public static async Task<ClassroomSession> JoinAsync(string address, string code, string alias)
    {
        var sessionAddress = NormalizeAddress(address);
        using var reply = await Http.PostAsJsonAsync(new Uri(new Uri(sessionAddress), "api/v1/enrollments"),
            new EnrollmentRequest(code, alias));
        if (reply.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidDataException("Check the classroom join code.");

        reply.EnsureSuccessStatusCode();
        var member = await reply.Content.ReadFromJsonAsync<Enrollment>()
            ?? throw new InvalidDataException("The service returned no enrollment.");
        var session = new ClassroomSession(sessionAddress, member);
        WriteJson(SessionPath, JsonSerializer.Serialize(session), privateFile: true);
        return session;
    }

    public static ClinicSaveStore Store(ClassroomSession session)
    {
        Directory.CreateDirectory(MemberPath(session));
        return new ClinicSaveStore(Database(session));
    }
    public static string Database(ClassroomSession session) => Path.Combine(MemberPath(session), "attempts.db");

    public static Assignment[] CachedAssignments(ClassroomSession session)
    {
        string path = Path.Combine(MemberPath(session), "assignments.json");
        return File.Exists(path) ? JsonSerializer.Deserialize<Assignment[]>(File.ReadAllText(path)) ?? [] : [];
    }

    public static async Task<Assignment[]> RefreshAsync(ClassroomSession session)
    {
        using var response = await SendAsync(session, HttpMethod.Get, "api/v1/assignments");
        response.EnsureSuccessStatusCode();
        var assignments = await response.Content.ReadFromJsonAsync<Assignment[]>() ?? [];
        foreach (var assignment in assignments)
        {
            string path = PackPath(session, assignment);
            if (!File.Exists(path))
            {
                using var content = await SendAsync(session, HttpMethod.Get,
                    $"api/v1/packs/{assignment.PackId}/versions/{assignment.PackVersion}");
                content.EnsureSuccessStatusCode();
                string json = await content.Content.ReadAsStringAsync();
                VerifyPack(json, path, assignment);
                WriteJson(path, json);
            }
            else
            {
                LoadPack(session, assignment);
            }
        }
        WriteJson(Path.Combine(MemberPath(session), "assignments.json"), JsonSerializer.Serialize(assignments));
        return assignments;
    }

    public static MissionPack LoadPack(ClassroomSession session, Assignment assignment)
    {
        string path = PackPath(session, assignment);
        return VerifyPack(File.ReadAllText(path), path, assignment);
    }

    public static async Task SyncAsync(ClassroomSession session)
    {
        var store = Store(session);
        foreach (var batch in store.PendingClassroomEvents())
        {
            using var reply = await SendAsync(session, HttpMethod.Post, "api/v1/learning-events/batch", JsonContent.Create(batch));
            if (reply.StatusCode == System.Net.HttpStatusCode.Conflict)
            {
                // The failed batch stays queued in ascending order for the next pass.
                continue;
            }

            reply.EnsureSuccessStatusCode();
            var receipt = await reply.Content.ReadFromJsonAsync<LearningReceipt>();
            if (receipt is not null)
            {
                var ids = receipt.AcknowledgedIds.Intersect(batch.Events.Select(item => item.Id), StringComparer.Ordinal);
                store.AcknowledgeClassroomEvents(batch.AttemptId, ids);
            }
        }
    }

    private static Task<HttpResponseMessage> SendAsync(ClassroomSession session, HttpMethod method, string path,
        HttpContent? content = null) => SendAuthorizedAsync(new Uri(new Uri(NormalizeAddress(session.Address)), path), session.Member.Token, method, content);

    private static async Task<HttpResponseMessage> SendAuthorizedAsync(Uri uri, string token, HttpMethod method, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, uri) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await Http.SendAsync(request);
    }

    private static string NormalizeAddress(string address)
    {
        if (!Uri.TryCreate(address.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var uri) ||
            (uri.Scheme != "https" && (uri.Scheme != "http" || !uri.IsLoopback)) ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new InvalidDataException("Enter an HTTPS classroom address or a local HTTP address.");
        return uri.AbsoluteUri;
    }

    private static string MemberPath(ClassroomSession session) => Path.Combine(Root, session.Member.MembershipId.ToString("N"));

    private static string PackPath(ClassroomSession session, Assignment assignment)
    {
        MissionPackValidator.RequireId(assignment.PackId, "pack ID");
        MissionPackValidator.RequireId(assignment.MissionId, "mission ID");
        if (assignment.PackVersion <= 0)
            throw new InvalidDataException("The assigned pack version must be positive.");
        return Path.Combine(MemberPath(session), "Content", assignment.PackId, $"{assignment.PackVersion}.json");
    }

    private static MissionPack VerifyPack(string json, string path, Assignment assignment)
    {
        var pack = MissionPackLoader.Load(json, path, GodotMissionPacks.AssetExists);
        if (pack.Id != assignment.PackId || pack.Version != assignment.PackVersion)
            throw new InvalidDataException("The downloaded pack differs from the assignment.");
        _ = MissionPackLoader.GetMission(pack, assignment.MissionId);
        return pack;
    }

    private static void WriteJson(string path, string json, bool privateFile = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = System.IO.FileAccess.Write };
            if (privateFile && !OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            using (var file = new FileStream(temporary, options))
            using (var writer = new StreamWriter(file))
                writer.Write(json);

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
