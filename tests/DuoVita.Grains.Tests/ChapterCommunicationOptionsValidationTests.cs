using DuoVita.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>Startup validation of ChapterCommunicationOptions (L4): the message limit can never
/// exceed the ChapterMessages.Body column (600) and numeric limits must be sane.</summary>
public sealed class ChapterCommunicationOptionsValidationTests
{
		private static ServiceProvider BuildServiceProviderWith(Dictionary<string, string?> settings)
		{
				var services = new ServiceCollection();
				var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
				services.AddApplicationCore(configuration);
				return services.BuildServiceProvider();
		}

		[Fact]
		public void Defaults_ValidateCleanly()
		{
				using var provider = BuildServiceProviderWith(new Dictionary<string, string?>());
				var options = provider.GetRequiredService<IOptions<ChapterCommunicationOptions>>().Value;
				Assert.InRange(options.MaxMessageLength, 1, 600);
				Assert.Equal(600, options.MaxMessageLength);
		}

		[Theory]
		[InlineData("601")]
		[InlineData("0")]
		[InlineData("-5")]
		public void MaxMessageLength_OutsideColumnLimit_FailsAtStartup(string value)
		{
				using var provider = BuildServiceProviderWith(new Dictionary<string, string?>
				{
						["ChapterCommunication:MaxMessageLength"] = value,
				});
				Assert.Throws<InvalidOperationException>(() =>
						provider.GetRequiredService<IOptions<ChapterCommunicationOptions>>().Value);
		}

		[Theory]
		[InlineData("ChapterCommunication:ReportRateLimit", "0")]
		[InlineData("ChapterCommunication:MessageRetentionDays", "0")]
		[InlineData("ChapterCommunication:ResolvedReportEvidenceDays", "0")]
		[InlineData("ChapterCommunication:RetentionSweepIntervalHours", "0")]
		public void NonPositiveLimits_FailAtStartup(string key, string value)
		{
				using var provider = BuildServiceProviderWith(new Dictionary<string, string?> { [key] = value });
				Assert.Throws<InvalidOperationException>(() =>
						provider.GetRequiredService<IOptions<ChapterCommunicationOptions>>().Value);
		}
}
