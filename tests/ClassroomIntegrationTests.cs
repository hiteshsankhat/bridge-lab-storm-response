using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using BridgeLab.Classroom;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace BridgeLab.Tests;

public sealed class ClassroomIntegrationTests
{
    [Fact]
    [Trait("Category", "Classroom")]
    public async Task OfflineAttemptsSyncOnceAndReportsAreTeacherScoped()
    {
        string connection = Environment.GetEnvironmentVariable("BRIDGE_LAB_TEST_POSTGRES")
            ?? throw new InvalidOperationException("Set BRIDGE_LAB_TEST_POSTGRES to the Docker PostgreSQL connection string.");
        string schema = $"test_{Guid.NewGuid():N}";
        await using var admin = new NpgsqlConnection(connection);
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE SCHEMA {schema}", admin).ExecuteNonQueryAsync();
        var folder = Directory.CreateTempSubdirectory("bridge-classroom-");
        try
        {
            string isolated = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema }.ConnectionString;
            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
            {
                web.UseEnvironment("Testing");
                web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Classroom"] = isolated,
                    ["PublishedContentRoot"] = CampaignTests.Game
                }));
            });
            using var teacher = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var store = factory.Services.GetRequiredService<ClassroomStore>();
            const string demoPassword = "test-classroom-only";
            await store.SeedTeacherAsync("teacher-one", demoPassword, "ROOM-ONE");
            await store.SeedTeacherAsync("teacher-two", demoPassword, "ROOM-TWO");
            var teacherId = (await store.SignInAsync("teacher-one", demoPassword, default))!.Value;
            var classroom = Assert.Single(await store.ClassroomsAsync(teacherId, default));

            using var response = await teacher.GetAsync($"/Classroom/{classroom.Id}");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            await LoginAsync(teacher, "teacher-one", demoPassword);
            string html = await teacher.GetStringAsync($"/Classroom/{classroom.Id}");
            using var assign = await teacher.PostAsync($"/Classroom/{classroom.Id}?handler=Assign",
                Form(html, ("selection", "bridge-lab-core|3|clinic-crossing")));
            Assert.Equal(HttpStatusCode.Redirect, assign.StatusCode);

            using var learner = factory.CreateClient();
            using var anonymous = await learner.GetAsync("/api/v1/assignments");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

            var enrollment = await EnrollAsync(learner, "ROOM-ONE", "Learner A");
            learner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", enrollment.Token);
            var assignment = Assert.Single((await learner.GetFromJsonAsync<Assignment[]>("/api/v1/assignments"))!);
            using var wrongVersion = await learner.GetAsync("/api/v1/packs/bridge-lab-core/versions/2");
            Assert.Equal(HttpStatusCode.NotFound, wrongVersion.StatusCode);
            using var pack = await learner.GetAsync("/api/v1/packs/bridge-lab-core/versions/3");
            pack.EnsureSuccessStatusCode();

            var offline = new ClinicSaveStore(Path.Combine(folder.FullName, "offline.db"));
            CampaignTests.FinishAssignedClinic(offline, assignment.Id, false);
            var batch = Assert.Single(offline.PendingClassroomEvents());
            using var gap = await learner.PostAsJsonAsync("/api/v1/learning-events/batch", batch with { Events = batch.Events[1..] });
            Assert.Equal(HttpStatusCode.Conflict, gap.StatusCode);
            Assert.Equal(1, (await gap.Content.ReadFromJsonAsync<SequenceGap>())!.ExpectedSequence);
            Assert.Equal(batch.Events, Assert.Single(offline.PendingClassroomEvents()).Events);

            using var extra = await learner.PostAsync("/api/v1/learning-events/batch",
                new StringContent(System.Text.Json.JsonSerializer.Serialize(batch).Insert(1, "\"snapshot\":{},"), Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);
            Assert.Empty(await store.SkillsAsync(classroom.Id, default));
            await SyncTwiceAsync(learner, batch);
            offline.AcknowledgeClassroomEvents(batch.AttemptId, batch.Events.Select(item => item.Id));
            Assert.Empty(offline.PendingClassroomEvents());

            using var second = factory.CreateClient();
            var member = await EnrollAsync(second, "ROOM-ONE", "Learner B");
            second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
            using var stolen = await second.PostAsJsonAsync("/api/v1/learning-events/batch", batch);
            Assert.Equal(HttpStatusCode.NotFound, stolen.StatusCode);
            CampaignTests.FinishAssignedClinic(offline, assignment.Id, true);
            await SyncTwiceAsync(second, Assert.Single(offline.PendingClassroomEvents()));
            Assert.Equal(new SkillRow("fraction_addition", 1, 1), Assert.Single(await store.SkillsAsync(classroom.Id, default)));
            Assert.Equal(2, (await store.CompletionsAsync(classroom.Id, default)).Count(row => row.Complete));
            Assert.Equal(new MisconceptionRow("add_denominators", 1), Assert.Single(await store.MisconceptionsAsync(classroom.Id, default)));

            string report = await teacher.GetStringAsync($"/Classroom/{classroom.Id}");
            Assert.Contains("2 of 2 complete", report);
            Assert.Contains("fraction addition", report);
            using var otherTeacher = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            await LoginAsync(otherTeacher, "teacher-two", demoPassword);
            using var result = await otherTeacher.GetAsync($"/Classroom/{classroom.Id}");
            Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
        }
        finally
        {
            folder.Delete(recursive: true);
            await new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", admin).ExecuteNonQueryAsync();
        }
    }

    private static async Task<Enrollment> EnrollAsync(HttpClient client, string code, string alias)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/enrollments", new EnrollmentRequest(code, alias));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Enrollment>())!;
    }

    private static async Task SyncTwiceAsync(HttpClient client, LearningBatch batch)
    {
        for (int retry = 0; retry < 2; retry++)
        {
            using var reply = await client.PostAsJsonAsync("/api/v1/learning-events/batch", batch);
            reply.EnsureSuccessStatusCode();
            Assert.Equal(batch.Events.Select(item => item.Id), (await reply.Content.ReadFromJsonAsync<LearningReceipt>())!.AcknowledgedIds);
        }
    }

    private static async Task LoginAsync(HttpClient client, string username, string password)
    {
        string html = await client.GetStringAsync("/Login");
        using var reply = await client.PostAsync("/Login", Form(html, ("Username", username), ("Password", password)));
        Assert.Equal(HttpStatusCode.Redirect, reply.StatusCode);
    }

    private static FormUrlEncodedContent Form(string html, params (string Name, string Value)[] fields)
    {
        string token = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(token);
        return new FormUrlEncodedContent(fields.Append((Name: "__RequestVerificationToken", Value: token))
            .Select(item => KeyValuePair.Create(item.Name, WebUtility.HtmlDecode(item.Value))));
    }
}
