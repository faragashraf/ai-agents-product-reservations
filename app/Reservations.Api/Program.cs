using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.FileProviders;
using Reservations.Api;

SQLitePCL.Batteries_V2.Init();
var builder = WebApplication.CreateBuilder(args);
var webRoot = builder.Configuration["Course:WebRoot"];
if (!string.IsNullOrWhiteSpace(webRoot))
{
    builder.Environment.WebRootPath = Path.GetFullPath(webRoot);
    builder.Environment.WebRootFileProvider = new PhysicalFileProvider(builder.Environment.WebRootPath);
}

var databasePath = Path.GetFullPath(builder.Configuration["Course:Database"] ?? "reservations.sqlite3");
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
var connection = new SqliteConnectionStringBuilder {
    DataSource = databasePath, ForeignKeys = true, DefaultTimeout = 5
}.ToString();

builder.Services.AddSingleton(new ReservationDatabase(connection));
builder.Services.AddSingleton<ReservationService>();
builder.Services.AddProblemDetails();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "Course.Reservations";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.HttpOnly = true;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();

var app = builder.Build();
app.Services.GetRequiredService<ReservationDatabase>().Initialize();
app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", (ReservationService service) =>
{
    _ = service.Count();
    return TypedResults.Ok(new { status = "ready" });
});

var api = app.MapGroup("/api");
api.MapGet("/products", (long? after, int? limit, ReservationService service) =>
    (after ?? 0) < 0 || (limit ?? 12) is < 1 or > 50
        ? Results.Problem(statusCode: 400, title: "invalid_page")
        : Results.Ok(service.Products(after ?? 0, limit ?? 12)));

api.MapGet("/session", (ClaimsPrincipal user) =>
    user.Identity?.IsAuthenticated == true
        ? Results.Ok(new {
            name = user.Identity.Name,
            role = user.FindFirstValue(ClaimTypes.Role),
            subject = user.FindFirstValue(ClaimTypes.NameIdentifier)
        })
        : Results.Ok(new { name = (string?)null, role = (string?)null, subject = (string?)null }));

if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Course:EnableDemoProfiles"))
{
    var profiles = new Dictionary<string, (string Name, string Role)>(StringComparer.Ordinal)
    {
        ["student-a"] = ("ندى", "customer"),
        ["student-b"] = ("عمر", "customer"),
        ["operator"] = ("مسؤول المتجر", "operator")
    };

    api.MapPost("/demo/session", async (DemoProfile request, HttpContext context) =>
    {
        var remote = context.Connection.RemoteIpAddress;
        if (remote is null || !IPAddress.IsLoopback(remote.IsIPv4MappedToIPv6 ? remote.MapToIPv4() : remote))
            return Results.NotFound();

        if (!profiles.TryGetValue(request.Profile ?? "", out var profile))
            return Results.Problem(statusCode: 400, title: "unknown_demo_profile");

        var identity = new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, request.Profile!),
            new Claim(ClaimTypes.Name, profile.Name),
            new Claim(ClaimTypes.Role, profile.Role)
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        await context.SignInAsync(new ClaimsPrincipal(identity));
        return Results.Ok(new { name = profile.Name, role = profile.Role, subject = request.Profile });
    });
}

api.MapPost("/reservations", (ReservationRequest request, ClaimsPrincipal user, ReservationService service) =>
{
    var result = service.Place(user.FindFirstValue(ClaimTypes.NameIdentifier)!, request);
    return result.Status switch
    {
        ReservationStatus.Created => Results.Created($"/api/reservations/{result.Value!.Id}", result.Value),
        ReservationStatus.Replayed => Results.Ok(result.Value),
        ReservationStatus.InvalidRequest => Results.Problem(statusCode: 400, title: "invalid_request"),
        ReservationStatus.ProductMissing => Results.Problem(statusCode: 404, title: "product_not_found"),
        ReservationStatus.SoldOut => Results.Problem(statusCode: 409, title: "sold_out"),
        ReservationStatus.SessionChanged => Results.Problem(statusCode: 409, title: "session_changed"),
        _ => Results.Problem(statusCode: 409, title: "attempt_product_mismatch")
    };
}).RequireAuthorization(policy => policy.RequireRole("customer").RequireClaim(ClaimTypes.NameIdentifier));

api.MapGet("/reservations/{id:long}", (long id, ClaimsPrincipal user, ReservationService service) =>
    service.ReservationFor(id, user.FindFirstValue(ClaimTypes.NameIdentifier)!) is { } found
        ? Results.Ok(found)
        : Results.NotFound()).RequireAuthorization(policy => policy.RequireRole("customer").RequireClaim(ClaimTypes.NameIdentifier));

api.MapGet("/operations/reservations/count", (ReservationService service) => Results.Ok(new { count = service.Count() }))
    .RequireAuthorization(policy => policy.RequireRole("operator"));

app.Run();

public sealed record DemoProfile(string? Profile);
