using Aspire.Hosting;

var builder = DistributedApplication.CreateBuilder(args);

// PostgreSQL resource with a persisted data volume for local F5 runs.
var postgres = builder.AddPostgres("postgres").WithDataVolume();
var database = postgres.AddDatabase("duovita");

// API hosts the co-hosted Orleans silo, SignalR hub and the synthetic REST contract.
builder.AddDotnetProject("api", "../DuoVita.Api/DuoVita.Api.csproj")
    .WithReference(database)
    .WaitFor(database);

// Worker drains the outbox, reconciles stale proposals and processes persisted AI jobs.
// It connects to the same PostgreSQL instance and the Orleans silo via ADO.NET clustering.
builder.AddDotnetProject("worker", "../DuoVita.Worker/DuoVita.Worker.csproj")
    .WithReference(database)
    .WaitFor(database);

builder.Build().Run();
