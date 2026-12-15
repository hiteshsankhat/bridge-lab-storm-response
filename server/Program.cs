using System.Threading.RateLimiting;
using BridgeLab.Classroom;
using Microsoft.AspNetCore.Authentication.Cookies;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorPages(options => options.Conventions.AuthorizePage("/Classroom"));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/Login";
    options.Cookie.Name = "BridgeLab.Teacher";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("signin", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("Classroom")
    ?? throw new InvalidOperationException("Set ConnectionStrings__Classroom.")));
builder.Services.AddSingleton<PublishedPacks>();
builder.Services.AddSingleton<ClassroomStore>();

var app = builder.Build();
var store = app.Services.GetRequiredService<ClassroomStore>();
await store.MigrateAsync();
if (app.Environment.IsDevelopment() && app.Configuration["Demo:TeacherPassword"] is { Length: >= 12 } password)
{
    await store.SeedTeacherAsync(app.Configuration["Demo:TeacherUsername"] ?? "demo-teacher", password,
        app.Configuration["Demo:JoinCode"] ?? "BRIDGE-LAB");
}

app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapRazorPages();
app.MapGet("/", () => Results.Redirect("/Classroom"));
var api = app.MapGroup("/api/v1");
api.MapPost("/enrollments", async (EnrollmentRequest request, ClassroomStore db, CancellationToken ct) =>
{
    if (request.Code?.Trim().Length is not (> 0 and <= 64) ||
        request.Alias?.Trim().Length is not (> 0 and <= 32) || request.Alias.Any(char.IsControl))
        return Results.BadRequest("Enter a join code and an alias of up to 32 characters.");

    return await db.EnrollAsync(request, ct) is { } enrollment ? Results.Ok(enrollment) : Results.NotFound();
}).RequireRateLimiting("signin");
api.MapGet("/assignments", async (HttpRequest request, ClassroomStore db, CancellationToken ct) =>
    await db.AuthenticateAsync(request, ct) is { } member
        ? Results.Ok(await db.AssignmentsAsync(member.ClassroomId, ct)) : Results.Unauthorized());
api.MapGet("/packs/{id}/versions/{version:int}", async (string id, int version, HttpRequest request,
    ClassroomStore db, PublishedPacks packs, CancellationToken ct) =>
{
    if (await db.AuthenticateAsync(request, ct) is not { } member)
        return Results.Unauthorized();
    var assignments = await db.AssignmentsAsync(member.ClassroomId, ct);
    return assignments.Any(item => item.PackId == id && item.PackVersion == version)
        ? Results.Bytes(packs.Bytes(id, version), "application/json") : Results.NotFound();
});
api.MapPost("/learning-events/batch", async (LearningBatch batch, HttpRequest request, ClassroomStore db, CancellationToken ct) =>
    await db.AuthenticateAsync(request, ct) is { } member
        ? await db.IngestAsync(member, batch, ct) : Results.Unauthorized())
    .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(65536));
await app.RunAsync();

public partial class Program;
