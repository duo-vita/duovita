using DuoVita.Application;
using DuoVita.Contracts;
using DuoVita.Domain;
using DuoVita.GrainInterfaces;
using DuoVita.Grains;
using NetArchTest.Rules;
using Xunit;

namespace DuoVita.Architecture.Tests;

public sealed class ArchitectureTests
{
    private const string InfrastructureNamespace = "DuoVita.Infrastructure";
    private const string ApiNamespace = "DuoVita.Api";

    [Fact]
    public void DomainHasNoFrameworkDependencies()
    {
        var result = Types.InAssembly(typeof(World).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(["Microsoft", "Orleans", "Npgsql", "FluentValidation", "System.Data"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ContractsHaveNoFrameworkDependencies()
    {
        var result = Types.InAssembly(typeof(WorldView).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(["Microsoft", "Orleans", "Npgsql", "FluentValidation"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ApplicationDoesNotDependOnInfrastructureOrOrleans()
    {
        var result = Types.InAssembly(typeof(WorldService).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny([InfrastructureNamespace, "Orleans", "Npgsql", "Microsoft.EntityFrameworkCore"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void GrainsDoNotDependOnInfrastructureOrApi()
    {
        var result = Types.InAssembly(typeof(WorldGrain).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny([InfrastructureNamespace, ApiNamespace, "Npgsql", "Microsoft.EntityFrameworkCore"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void GrainInterfacesOnlyDependOnOrleansAbstractions()
    {
        var result = Types.InAssembly(typeof(IWorldGrain).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny([InfrastructureNamespace, ApiNamespace, "DuoVita.Application", "DuoVita.Grains"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    [Fact]
    public void ApiDependsOnApplicationInfrastructureGrainsAndContracts()
    {
        var assembly = typeof(DuoVita.Api.Auth.SessionContextFactory).Assembly;
        var referenced = assembly.GetReferencedAssemblies().Select(reference => reference.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("DuoVita.Application", referenced);
        Assert.Contains(InfrastructureNamespace, referenced);
        Assert.Contains("DuoVita.Grains", referenced);
        Assert.Contains("DuoVita.Contracts", referenced);
    }
    [Fact]
    public void InfrastructureDoesNotDependOnApiOrGrains()
    {
        var result = Types.InAssembly(typeof(DuoVita.Infrastructure.Persistence.DuoVitaDbContext).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny([ApiNamespace, "DuoVita.Grains", "DuoVita.GrainInterfaces"])
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join("\n", result.FailingTypeNames ?? []));
    }

    private static void AssertDependency(System.Reflection.Assembly assembly, string dependency)
    {
        var result = Types.InAssembly(assembly).Should().HaveDependencyOn(dependency).GetResult();
        Assert.True(result.IsSuccessful, $"Expected a dependency on {dependency}. Failing: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}