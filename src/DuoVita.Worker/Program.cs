using DuoVita.Application;
using DuoVita.Infrastructure;
using DuoVita.Infrastructure.Orleans;
using DuoVita.Migrations;
using DuoVita.Worker.Ai;
using DuoVita.Worker.Orleans;
using DuoVita.Worker.Reconciliation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orleans.Hosting;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
// The worker is a background host: no request-scoped application services (WorldService needs the
// API's IWorldGateway). Core options/validators + infrastructure + Orleans client + hosted services.
// Hosted services start in registration order: the schema must be ready before the outbox relay polls.
builder.Services.AddApplicationCore(builder.Configuration);
builder.Services.AddMigrations();
builder.Services.AddInfrastructure(builder.Configuration);

builder.UseOrleansClient(client =>
    client.AddDuoVitaClient(builder.Configuration, typeof(DuoVita.GrainInterfaces.IWorldGrain).Assembly));

builder.Services.AddSingleton<IWorldEventPublisher, OrleansWorldEventPublisher>();
builder.Services.AddHostedService<OverdueReconciliationService>();
builder.Services.AddHostedService<AiJobWorker>();

var host = builder.Build();
host.Run();
