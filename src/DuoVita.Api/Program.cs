using System.Threading.RateLimiting;
using DuoVita.Api.Auth;
using DuoVita.Api.Hosting;
using DuoVita.Api.Endpoints;
using DuoVita.Api.ErrorHandling;
using DuoVita.Api.OpenApi;
using DuoVita.Api.Orleans;
using DuoVita.Application;
using DuoVita.Grains;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Migrations;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Orleans.Hosting;

const long MaxRequestBodySizeBytes = 25 * 1024 * 1024;
const long JsonRequestBodySizeBytes = 256 * 1024;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
// Hosted services start in registration order: the schema must be ready before the outbox relay polls.
builder.Services.AddApiApplication(builder.Configuration);
// Synthetic participant login defaults on only in Development. Admin login additionally requires its
// own switch outside Development, preventing AllowSyntheticAuth from unintentionally minting admins.
builder.Services.PostConfigure<AuthOptions>(options =>
{
    if (builder.Configuration[$"{AuthOptions.SectionName}:AllowSyntheticAuth"] is null)
    {
        options.AllowSyntheticAuth = builder.Environment.IsDevelopment();
    }

    if (builder.Configuration[$"{AuthOptions.SectionName}:AllowSyntheticAdminAuth"] is null)
    {
        options.AllowSyntheticAdminAuth = builder.Environment.IsDevelopment();
    }
});
builder.Services.AddOptions<ApiRateLimitOptions>()
    .Bind(builder.Configuration.GetSection(ApiRateLimitOptions.SectionName))
    .Validate(options => options.PermitLimit > 0, "ApiRateLimit:PermitLimit must be greater than zero.")
    .Validate(options => options.WindowSeconds > 0, "ApiRateLimit:WindowSeconds must be greater than zero.")
    .ValidateOnStart();
builder.Services.AddRateLimiter(rateLimiterOptions =>
{
    rateLimiterOptions.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    rateLimiterOptions.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
    {
        if (!httpContext.Request.Path.StartsWithSegments("/api"))
        {
            return RateLimitPartition.GetNoLimiter("non-api");
        }

        var identity = httpContext.User.Identity?.IsAuthenticated == true
            ? httpContext.User.Identity.Name
            : null;
        var partitionKey = identity is not null
            ? $"user:{identity}"
            : $"ip:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
        var options = httpContext.RequestServices.GetRequiredService<IOptions<ApiRateLimitOptions>>().Value;

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = options.PermitLimit,
            Window = TimeSpan.FromSeconds(options.WindowSeconds),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true,
        });
    });
    rateLimiterOptions.OnRejected = async (context, cancellationToken) =>
    {
        var retryAfterSeconds = 0;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        await ProblemDetailsWriter.WriteAsync(
            context.HttpContext,
            StatusCodes.Status429TooManyRequests,
            "Too Many Requests",
            "The API rate limit for this client has been exceeded.");
    };
});
builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = MaxRequestBodySizeBytes);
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
// #53: activates the singleton progression scanner grain (durable Orleans reminder) once the
// co-hosted silo is reachable; disabled together with the scanner by Reminders:Enabled=false.
builder.Services.AddHostedService<ProgressionScannerBootstrap>();

builder.Host.UseOrleans(siloBuilder => siloBuilder.AddDuoVitaSilo(builder.Configuration));

var app = builder.Build();

// Forwarded headers are trusted only from loopback and the Docker private networks, so the proxy's
// scheme reaches cookie authentication before any auth middleware runs.
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    if (!IsJsonApiRequest(context.Request))
    {
        await next(context);
        return;
    }

    var bodySizeFeature = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
    if (bodySizeFeature is { IsReadOnly: false })
    {
        bodySizeFeature.MaxRequestBodySize = JsonRequestBodySizeBytes;
    }

    if (context.Request.ContentLength > JsonRequestBodySizeBytes)
    {
        await WritePayloadTooLargeAsync(context);
        return;
    }

    try
    {
        await next(context);
    }
    catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge
        && !context.Response.HasStarted)
    {
        await WritePayloadTooLargeAsync(context);
    }
});
app.UseAuthentication();
// The limiter sees the trusted forwarded address and the authenticated synthetic user. It queues no
// requests and is bypassed for non-/api routes such as health and static assets.
app.UseRateLimiter();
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

static bool IsJsonApiRequest(HttpRequest request) =>
    request.Path.StartsWithSegments("/api")
    && request.HasJsonContentType()
    && request.Method != HttpMethods.Get
    && request.Method != HttpMethods.Head;

static Task WritePayloadTooLargeAsync(HttpContext context) =>
    Results.Problem(
        statusCode: StatusCodes.Status413PayloadTooLarge,
        title: "Payload Too Large",
        detail: $"The JSON request body must not exceed {JsonRequestBodySizeBytes / 1024} KB.",
        type: "https://duovita.invalid/problems/payload-too-large").ExecuteAsync(context);

/// <summary>Makes the separate participant and administrator synthetic-auth posture explicit.</summary>
static void LogSyntheticAuthenticationState(WebApplication app)
{
    var authOptions = app.Services.GetRequiredService<IOptions<AuthOptions>>().Value;
    if (!authOptions.AllowSyntheticAuth)
    {
        app.Logger.LogInformation("Synthetic authentication is disabled; /api/auth/login refuses to issue sessions.");
        return;
    }

    if (!authOptions.AllowSyntheticAdminAuth)
    {
        var message = app.Environment.IsDevelopment()
            ? "Synthetic participant authentication is enabled for Development; synthetic admin login is disabled."
            : "Synthetic participant authentication is enabled outside Development; synthetic admin login remains disabled.";
        app.Logger.LogWarning("{SyntheticAuthenticationState}", message);
        return;
    }

    if (app.Environment.IsDevelopment())
    {
        app.Logger.LogInformation("Synthetic participant and admin authentication are enabled for Development.");
        return;
    }

    app.Logger.LogWarning(
        "Synthetic authentication, including password-less admin login, is ENABLED outside Development by separate operator switches. " +
        "This configuration must never be exposed publicly.");
}

/// <summary>Exposes the API entry point to WebApplicationFactory integration tests.</summary>
public partial class Program;
