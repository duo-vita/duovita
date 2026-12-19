using DuoVita.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DuoVita.Migrations;

/// <summary>Design-time factory used by `dotnet ef migrations add`.</summary>
public sealed class DuoVitaDbContextFactory : IDesignTimeDbContextFactory<DuoVitaDbContext>
{
    public DuoVitaDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DuoVita")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__Dating")
            ?? "Host=localhost;Port=5432;Database=duovita;Username=duovita;Password=duovita";

        var options = new DbContextOptionsBuilder<DuoVitaDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly("DuoVita.Migrations"))
            .Options;

        return new DuoVitaDbContext(options);
    }
}
