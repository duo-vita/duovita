using DuoVita.Contracts;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace DuoVita.Api.Endpoints;

public static class HealthEndpoints
{
    private const string Stage = "foundation";

    /// <summary>Minimal public liveness payload; dependency detail is only exposed by the readiness endpoints.</summary>
    private sealed record LivenessView(string Status);

    private static readonly string Version =
        typeof(HealthEndpoints).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/health").AllowAnonymous().WithTags("health");

        group.MapGet("/", async (HealthCheckService healthCheckService, CancellationToken cancellationToken) =>
        {
            var report = await healthCheckService.CheckHealthAsync(cancellationToken);
            return Results.Json(ToView(report));
        })
        .Produces<HealthView>(StatusCodes.Status200OK);

        // Root liveness alias required by Docker healthchecks and CI (Caddy routes /api/* without stripping).
        // It is intentionally minimal (no dependency detail); readiness lives at /api/health/ready.
        app.MapGet("/health", () => Results.Json(new LivenessView(HealthValues.Ok)))
            .AllowAnonymous()
            .WithTags("health")
            .ExcludeFromDescription();
        group.MapGet("/live", () => Results.Json(new HealthView(HealthValues.Ok, Stage, HealthValues.Ok, HealthValues.Ok, Version)))
        .Produces<HealthView>(StatusCodes.Status200OK);

        group.MapGet("/ready", async (HealthCheckService healthCheckService, CancellationToken cancellationToken) =>
        {
            var report = await healthCheckService.CheckHealthAsync(
                predicate: check => check.Tags.Contains("ready"),
                cancellationToken);
            var view = ToView(report);
            return Results.Json(view, statusCode: report.Status == HealthStatus.Healthy
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable);
        })
        .Produces<HealthView>(StatusCodes.Status200OK)
        .Produces<HealthView>(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static HealthView ToView(HealthReport report)
    {
        var database = report.Entries.TryGetValue("database", out var databaseCheck)
            && databaseCheck.Status == HealthStatus.Healthy
                ? HealthValues.Ok
                : HealthValues.Unavailable;
        var orleans = report.Entries.TryGetValue("orleans", out var orleansCheck)
            && orleansCheck.Status == HealthStatus.Healthy
                ? HealthValues.Ok
                : HealthValues.Unavailable;

        return new HealthView(
            report.Status == HealthStatus.Healthy ? HealthValues.Ok : HealthValues.Degraded,
            Stage,
            database,
            orleans,
            Version);
    }
}
