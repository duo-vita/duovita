using System.Reflection;
using DuoVita.Application;
using DuoVita.Worker.Ai;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Orleans;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Regression for the compose observation: when the API container (the Orleans silo) is recreated,
/// the worker's job poll used to throw OrleansMessageRejectionException, which stopped the host and
/// triggered a container restart. Transient cluster outages must be retried instead.
/// </summary>
public sealed class AiJobWorkerTests
{
    [Fact]
    public async Task ProcessOneSafely_SwallowsClusterRejectionAndKeepsTheHostAlive()
    {
        var client = DispatchProxy.Create<IClusterClient, ThrowingClientProxy>();
        var worker = new AiJobWorker(client, null!, null!, Options.Create(new AiOptions()), NullLogger<AiJobWorker>.Instance);

        var processed = await worker.ProcessOneSafelyAsync(CancellationToken.None);

        Assert.False(processed);
        Assert.Equal(1, ((ThrowingClientProxy)(object)client).Calls);
    }

    [Fact]
    public async Task ProcessOneSafely_StillPropagatesProgrammingErrors()
    {
        var client = DispatchProxy.Create<IClusterClient, ThrowingClientProxy>();
        ((ThrowingClientProxy)(object)client).Exception = new InvalidOperationException("bug");
        var worker = new AiJobWorker(client, null!, null!, Options.Create(new AiOptions()), NullLogger<AiJobWorker>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            worker.ProcessOneSafelyAsync(CancellationToken.None));
    }

    public class ThrowingClientProxy : DispatchProxy
    {
        public Exception Exception { get; set; } = new OrleansException("No gateways available");

        public int Calls { get; private set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw Exception;
        }
    }
}
