using DuoVita.Application;
using Xunit;

namespace DuoVita.Grains.Tests;

/// <summary>#53 T005: UTC-stored deadlines, IANA zone math and DST edges (Europe/Berlin).</summary>
public sealed class QuietHoursTests
{
		private const string Berlin = "Europe/Berlin";
		private const string Moscow = "Europe/Moscow";

		[Theory]
		[InlineData("22:30", 1350)]
		[InlineData("07:00", 420)]
		[InlineData("00:00", 0)]
		[InlineData("23:59", 1439)]
		[InlineData("07:00:00", 420)]
		public void ParseWallClock_MapsHHmmToMinutesOfDay(string input, int expected)
		{
				Assert.Equal(expected, QuietHours.ParseWallClockMinutes(input));
		}

		[Theory]
		[InlineData("")]
		[InlineData("7")]
		[InlineData("24:00")]
		[InlineData("07:60")]
		[InlineData("not-a-time")]
		[InlineData("07:00:01")]
		public void ParseWallClock_RejectsInvalidInput(string input)
		{
				Assert.Null(QuietHours.ParseWallClockMinutes(input));
		}

		[Fact]
		public void FormatWallClock_ProducesCanonicalHHmm()
		{
				Assert.Equal("07:00", QuietHours.FormatWallClock(420));
				Assert.Equal("22:30", QuietHours.FormatWallClock(1350));
		}

		[Fact]
		public void IsValidTimeZone_AcceptsIanaNamesAndRejectsGuesses()
		{
				Assert.True(QuietHours.IsValidTimeZone(Berlin));
				Assert.True(QuietHours.IsValidTimeZone(Moscow));
				Assert.True(QuietHours.IsValidTimeZone("Europe/Moscow "));
				Assert.False(QuietHours.IsValidTimeZone("Mars/Olympus"));
				Assert.False(QuietHours.IsValidTimeZone(null));
				Assert.False(QuietHours.IsValidTimeZone(""));
		}

		[Fact]
		public void StoredDeadline_IsUtcAndUnchangedByQuietHours()
		{
				// 2026-06-15 03:00 UTC = 05:00 in Berlin: inside a 22:00-07:00 quiet window.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero);

				Assert.True(QuietHours.IsInside(dueUtc, Berlin, 22 * 60, 7 * 60));

				var nextAllowed = QuietHours.NextAllowedUtc(dueUtc, Berlin, 22 * 60, 7 * 60);
				Assert.NotNull(nextAllowed);
				// First allowed local wall-clock time: 07:00 Berlin (CEST, UTC+2) on the same day.
				Assert.Equal(new DateTimeOffset(2026, 6, 15, 5, 0, 0, TimeSpan.Zero), nextAllowed);
				// The stored deadline itself is never rewritten by the deferral.
				Assert.Equal(new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero), dueUtc);
		}

		[Fact]
		public void OutsideQuietHours_ReturnsNullNextAllowed()
		{
				// 2026-06-15 09:00 UTC = 11:00 Berlin: outside the window.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.Zero);
				Assert.False(QuietHours.IsInside(dueUtc, Berlin, 22 * 60, 7 * 60));
				Assert.Null(QuietHours.NextAllowedUtc(dueUtc, Berlin, 22 * 60, 7 * 60));
		}

		[Fact]
		public void WrapMidnightWindow_LateSideDefersToTomorrowMorning()
		{
				// 2026-06-15 21:30 UTC = 23:30 Berlin: inside 22:00-07:00 on the late side.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 21, 30, 0, TimeSpan.Zero);
				var nextAllowed = QuietHours.NextAllowedUtc(dueUtc, Berlin, 22 * 60, 7 * 60);

				Assert.NotNull(nextAllowed);
				Assert.Equal(new DateTimeOffset(2026, 6, 16, 5, 0, 0, TimeSpan.Zero), nextAllowed);
		}

		[Fact]
		public void BerlinSpringForwardGap_ResolvesToFirstInstantAfterTheGap()
		{
				// Berlin 2026-03-29: 02:00 local springs to 03:00. A quiet window ending at 02:30 local
				// does not exist that day; the first allowed instant is the moment the gap closes (03:00
				// local, 01:00 UTC).
				var dueUtc = new DateTimeOffset(2026, 3, 28, 23, 0, 0, TimeSpan.Zero); // 2026-03-29 00:00 Berlin
				var nextAllowed = QuietHours.NextAllowedUtc(dueUtc, Berlin, 22 * 60, 2 * 60 + 30);

				Assert.NotNull(nextAllowed);
				Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 0, 0, TimeSpan.Zero), nextAllowed);
		}

		[Fact]
		public void BerlinFallBackOverlap_PicksTheLaterInstantOfTheRepeatedHour()
		{
				// Berlin 2026-10-25: 03:00 local falls back to 02:00. A window ending 02:30 local maps to
				// the later (post-transition) 02:30, i.e. 01:30 UTC.
				var dueUtc = new DateTimeOffset(2026, 10, 24, 21, 0, 0, TimeSpan.Zero); // 2026-10-24 23:00 Berlin
				var nextAllowed = QuietHours.NextAllowedUtc(dueUtc, Berlin, 22 * 60, 2 * 60 + 30);

				Assert.NotNull(nextAllowed);
				Assert.Equal(new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero), nextAllowed);
		}

		[Fact]
		public void EqualStartAndEnd_DisablesQuietHours()
		{
				var dueUtc = new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero);
				Assert.False(QuietHours.IsInside(dueUtc, Berlin, 420, 420));
				Assert.Null(QuietHours.NextAllowedUtc(dueUtc, Berlin, 420, 420));
		}

		[Fact]
		public void FixedOffsetZone_IsHandledSanityCorrectly()
		{
				// IANA fixed-offset zones are valid zones and behave exactly as their offset says.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 3, 0, 0, TimeSpan.Zero); // 07:00 in Etc/GMT-5? offset +5h
				Assert.True(QuietHours.IsValidTimeZone("Etc/GMT-5"));
				// Etc/GMT-5 is UTC+5: due 08:00 local, inside 07:00-09:00.
				Assert.True(QuietHours.IsInside(dueUtc, "Etc/GMT-5", 7 * 60, 9 * 60));
				var nextAllowed = QuietHours.NextAllowedUtc(dueUtc, "Etc/GMT-5", 7 * 60, 9 * 60);
				Assert.Equal(new DateTimeOffset(2026, 6, 15, 4, 0, 0, TimeSpan.Zero), nextAllowed);
		}

		[Fact]
		public void MoscowWindow_BehavesWithoutDstSurprises()
		{
				// Moscow is fixed UTC+3: 2026-06-15 04:00 UTC = 07:00 local, inside 06:00-08:00.
				var dueUtc = new DateTimeOffset(2026, 6, 15, 4, 0, 0, TimeSpan.Zero);
				Assert.True(QuietHours.IsInside(dueUtc, Moscow, 6 * 60, 8 * 60));
				Assert.Equal(
						new DateTimeOffset(2026, 6, 15, 5, 0, 0, TimeSpan.Zero),
						QuietHours.NextAllowedUtc(dueUtc, Moscow, 6 * 60, 8 * 60));
		}
}
