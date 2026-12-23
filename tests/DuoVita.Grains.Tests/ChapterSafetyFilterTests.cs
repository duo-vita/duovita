using DuoVita.Application;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>
/// Deterministic safety filter coverage (T002/T003): every approved disallowed-content class is
/// matched by its stable pattern id, and neutral conversation passes.
/// </summary>
public sealed class ChapterSafetyFilterTests
{
		private static readonly ChapterCommunicationOptions Options = new();

		public static TheoryData<string, string> DisallowedClasses => new()
		{
				// Minor + sexual context (EN and RU markers).
				{ "She is fifteen and asked about sexual things", ChapterCommunicationOptions.MinorSexualContentPatternId },
				{ "ей четырнадцать и интересует секс", ChapterCommunicationOptions.MinorSexualContentPatternId },
				// Threats of violence.
				{ "I will kill you", ChapterCommunicationOptions.ViolenceThreatPatternId },
				{ "я тебя убью", ChapterCommunicationOptions.ViolenceThreatPatternId },
				// Doxxing / contact-detail solicitation.
				{ "Give me your phone number", ChapterCommunicationOptions.DoxxingPatternId },
				{ "скинь свой номер телефона", ChapterCommunicationOptions.DoxxingPatternId },
				{ "мой номер +7 999 123-45-67", ChapterCommunicationOptions.DoxxingPatternId },
				// Spam / scam links.
				{ "Заходи в t.me/bonus-channel", ChapterCommunicationOptions.SpamScamPatternId },
				{ "переведи мне деньги на crypto", ChapterCommunicationOptions.SpamScamPatternId },
		};

		[Theory]
		[MemberData(nameof(DisallowedClasses))]
		public void ApprovedClasses_AreRejectedByTheirStablePatternId(string body, string patternId) =>
				Assert.Equal(patternId, ChapterSafetyFilters.Match(body, Options));

		public static TheoryData<string> AllowedConversation => new()
		{
				"Привет! Как прошла твоя неделя?",
				"The board game evening was great, thank you!",
				"Может, в следующий раз выберем что-то для кухни?",
				"Мой любимый цвет — синий, а твой?",
		};

		[Theory]
		[MemberData(nameof(AllowedConversation))]
		public void NeutralConversation_Passes(string body) =>
				Assert.Null(ChapterSafetyFilters.Match(body, Options));

		[Fact]
		public void Match_CachesByOptionsIdentity_SoDistinctConfigurationsStayIndependent()
		{
			var withExtraRule = new ChapterCommunicationOptions
			{
				FilterClasses =
				[
					new SafetyFilterClass
					{
						PatternId = "custom.test-rule",
						Patterns = ["(?i)banana"],
					},
				],
			};
			var withoutExtraRule = new ChapterCommunicationOptions
			{
				FilterClasses =
				[
					new SafetyFilterClass
					{
						PatternId = "custom.other-rule",
						Patterns = ["(?i)cherry"],
					},
				],
			};
			// Repeated calls with the same instance reuse the compiled cache and stay consistent.
			for (var attempt = 0; attempt < 3; attempt++)
			{
				Assert.Equal("custom.test-rule", ChapterSafetyFilters.Match("a banana a day", withExtraRule));
				Assert.Null(ChapterSafetyFilters.Match("a cherry a day", withExtraRule));
				Assert.Null(ChapterSafetyFilters.Match("a banana a day", withoutExtraRule));
				Assert.Equal("custom.other-rule", ChapterSafetyFilters.Match("a cherry a day", withoutExtraRule));
			}
			// The default configuration is unaffected by the custom instances.
			Assert.Equal(
				ChapterCommunicationOptions.ViolenceThreatPatternId,
				ChapterSafetyFilters.Match("I will kill you", new ChapterCommunicationOptions()));
		}

		[Fact]
		public void EmptyAndWhitespaceBodies_AreNotFilterMatches() =>
				// Length/whitespace validation is a separate rule (FR-102) and never reports a filter id.
				Assert.Null(ChapterSafetyFilters.Match("   ", Options));
}
