using DuoVita.Api.Auth;
using DuoVita.Api.Endpoints;
using DuoVita.Api.ErrorHandling;
using DuoVita.Api.OpenApi;
using DuoVita.Api.Orleans;
using DuoVita.Application;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Migrations;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Orleans.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
// Hosted services start in registration order: the schema must be ready before the outbox relay polls.
builder.Services.AddApiApplication(builder.Configuration);
builder.Services.AddMigrations();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSyntheticCookieAuth();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSignalR();
builder.Services.AddContractOpenApi();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
});
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddSingleton<IWorldGateway, OrleansWorldGateway>();
builder.Services.AddSingleton<SignalRWorldEventPublisher>();
builder.Services.AddHostedService(serviceProvider => serviceProvider.GetRequiredService<SignalRWorldEventPublisher>());

builder.Host.UseOrleans(siloBuilder =>
    siloBuilder.AddDuoVitaSilo(builder.Configuration, typeof(DuoVita.Grains.WorldGrain).Assembly));

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

// Raw generator output for diagnostics; the canonical document is served by MapContractOpenApi.
app.MapOpenApi("/openapi/v1/generated.json");
app.MapContractOpenApi();
app.MapApiEndpoints();
app.MapHealthEndpoints();
app.MapHub<DuoVita.Api.Hubs.WorldsHub>("/hubs/worlds").RequireAuthorization();

app.Run();

/// <summary>Exposes the API entry point to WebApplicationFactory integration tests.</summary>
public partial class Program;
