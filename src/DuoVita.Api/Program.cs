using DuoVita.Api.Auth;
using DuoVita.Api.Hosting;
using DuoVita.Api.Endpoints;
using DuoVita.Api.ErrorHandling;
using DuoVita.Api.OpenApi;
using DuoVita.Api.Orleans;
using DuoVita.Application;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Migrations;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Orleans.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
// Hosted services start in registration order: the schema must be ready before the outbox relay polls.
builder.Services.AddApiApplication(builder.Configuration);
// Synthetic login mints admin-capable demo sessions without a password: Development only, unless the
// operator opts in explicitly with Auth:AllowSyntheticAuth=true.
builder.Services.PostConfigure<AuthOptions>(options =>
{
    if (builder.Configuration[$"{AuthOptions.SectionName}:AllowSyntheticAuth"] is null)
    {
        options.AllowSyntheticAuth = builder.Environment.IsDevelopment();
    }
});
builder.Services.AddMigrations();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSyntheticCookieAuth(builder.Environment);
// The synthetic session cookie is protected with Data Protection keys; persisting them to a shared
// directory keeps sessions alive across restarts and replicas instead of losing them on every restart.
builder.Services.AddDataProtectionKeyPersistence(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSignalR();
builder.Services.AddContractOpenApi();
// Surface empty/invalid JSON bodies as exceptions so they become ProblemDetails (contract: 400).
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddSingleton<IWorldGateway, OrleansWorldGateway>();
builder.Services.AddSingleton<SignalRWorldEventPublisher>();
builder.Services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<SignalRWorldEventPublisher>());

builder.Host.UseOrleans(siloBuilder => siloBuilder.AddDuoVitaSilo(builder.Configuration));

var app = builder.Build();

// Forwarded headers are trusted only from loopback and the Docker private networks, so the proxy's
// scheme reaches cookie authentication before any auth middleware runs.
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

// OpenAPI is a development/diagnostic surface: not mapped outside Development.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/v1/generated.json").AllowAnonymous();
    app.MapContractOpenApi();
}

app.MapApiEndpoints();
app.MapHealthEndpoints();
app.MapHub<DuoVita.Api.Hubs.WorldsHub>("/hubs/worlds").RequireAuthorization();

LogSyntheticAuthenticationState(app);
app.LogDataProtectionState();
app.LogAllowedHostsState();

app.Run();

/// <summary>
/// Makes the synthetic-authentication posture explicit at startup. Enabling it outside Development is
/// an operator decision (Auth:AllowSyntheticAuth=true) and is called out loudly because it issues
/// admin-capable sessions without a password.
/// </summary>
static void LogSyntheticAuthenticationState(WebApplication app)
{
    var authOptions = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
    if (!authOptions.AllowSyntheticAuth)
    {
        app.Logger.LogInformation("Synthetic authentication is disabled; /api/auth/login refuses to issue sessions.");
        return;
    }

    if (app.Environment.IsDevelopment())
    {
        app.Logger.LogInformation("Synthetic authentication is enabled for the Development environment.");
        return;
    }

    app.Logger.LogWarning(
        "Synthetic authentication is ENABLED outside Development (Auth:AllowSyntheticAuth=true). " +
        "It issues password-less admin-capable demo sessions and must never be exposed publicly.");
}

/// <summary>Exposes the API entry point to WebApplicationFactory integration tests.</summary>
public partial class Program;
