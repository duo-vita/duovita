using DuoVita.GrainInterfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans;

namespace DuoVita.Grains;

/// <summary>
/// Activates the singleton progression scanner grain once the cluster client is up so its durable
/// Orleans reminder exists (FR-203). The reminder itself survives restarts in the Orleans reminders
/// table; this bootstrap only repairs it when it is missing. Disabled by "Reminders:Enabled": false
/// so tests and specialized hosts keep full determinism.
/// </summary>
public sealed class ProgressionScannerBootstrap(
		IClusterClient clusterClient,
		IOptions<Application.ReminderOptions> reminderOptions,
		ILogger<ProgressionScannerBootstrap> logger) : BackgroundService
{
		protected override async Task ExecuteAsync(CancellationToken stoppingToken)
		{
				if (!reminderOptions.Value.Enabled)
				{
						logger.LogInformation("Progression scanner is disabled by configuration; bootstrap exiting.");
						return;
				}

				var grain = clusterClient.GetGrain<IProgressionScannerGrain>(ProgressionScannerGrainKey.Singleton);
				while (!stoppingToken.IsCancellationRequested)
				{
						try
						{
								await grain.EnsureStartedAsync(stoppingToken);
								logger.LogInformation("Progression scanner grain is active.");
								return;
						}
						catch (Exception exception) when (exception is not OperationCanceledException)
						{
								logger.LogWarning(exception, "Progression scanner bootstrap retrying; cluster not ready yet.");
								await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
						}
				}
		}
}
