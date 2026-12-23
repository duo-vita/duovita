using NodaTime;
using NodaTime.TimeZones;

namespace DuoVita.Application;

/// <summary>
/// FR-205: quiet-hour math in the participant's IANA time zone. Deadlines are stored in UTC and
/// never change; only delivery timing is computed in the zone, so zone changes and DST transitions
/// affect future calculations only. A window where start equals end means quiet hours are disabled.
/// </summary>
public static class QuietHours
{
		/// <summary>Parses "HH:mm" (or "HH:mm:ss") wall-clock input into minutes-of-day; null when invalid.</summary>
		public static int? ParseWallClockMinutes(string? input)
		{
				if (string.IsNullOrWhiteSpace(input))
				{
						return null;
				}

				var parts = input.Split(':');
				if (parts.Length is < 2 or > 3 ||
						!int.TryParse(parts[0], out var hours) ||
						!int.TryParse(parts[1], out var minutes))
				{
						return null;
				}

				if (parts.Length == 3 && (!int.TryParse(parts[2], out var seconds) || seconds != 0))
				{
						return null;
				}

				if (hours is < 0 or > 23 || minutes is < 0 or > 59)
				{
						return null;
				}

				return hours * 60 + minutes;
		}

		/// <summary>Formats minutes-of-day back to the canonical "HH:mm" wire value.</summary>
		public static string FormatWallClock(int minutesOfDay) =>
				$"{minutesOfDay / 60:D2}:{minutesOfDay % 60:D2}";

		public static bool IsValidTimeZone(string? ianaTimeZone) =>
				!string.IsNullOrWhiteSpace(ianaTimeZone) &&
				DateTimeZoneProviders.Tzdb.GetZoneOrNull(ianaTimeZone.Trim()) is not null;

		/// <summary>True when <paramref name="dueUtc"/> falls inside the quiet window in the zone.</summary>
		public static bool IsInside(
				DateTimeOffset dueUtc,
				string ianaZone,
				int quietStartMinutes,
				int quietEndMinutes)
		{
				if (quietStartMinutes == quietEndMinutes)
				{
						return false;
				}

				var local = Instant.FromDateTimeOffset(dueUtc).InZone(DateTimeZoneProviders.Tzdb[ianaZone]).LocalDateTime;
				var minuteOfDay = (local.Hour * 60) + local.Minute;

				return InWindow(minuteOfDay, quietStartMinutes, quietEndMinutes);
		}

		/// <summary>
		/// The first UTC instant after <paramref name="dueUtc"/> outside the quiet window, or null when
		/// <paramref name="dueUtc"/> is already allowed. The target is a participant-local wall-clock
		/// time resolved with the forward-shifted resolver, so spring-forward gaps and fall-back
		/// overlaps land deterministically on the first allowed local time after the window.
		/// </summary>
		public static DateTimeOffset? NextAllowedUtc(
				DateTimeOffset dueUtc,
				string ianaZone,
				int quietStartMinutes,
				int quietEndMinutes)
		{
				if (quietStartMinutes == quietEndMinutes ||
						!IsInside(dueUtc, ianaZone, quietStartMinutes, quietEndMinutes))
				{
						return null;
				}

				var zone = DateTimeZoneProviders.Tzdb[ianaZone];
				var zoned = Instant.FromDateTimeOffset(dueUtc).InZone(zone);
				var endWall = LocalTime.FromMinutesSinceMidnight(quietEndMinutes);
				var minuteOfDay = (zoned.Hour * 60) + zoned.Minute;

				// Same-day window (start < end): due is inside [start, end) on its own day, so the first
				// allowed instant is that day's window end. Wrap-midnight windows (start > end): a due
				// instant on the late side (>= start) waits for tomorrow's end; one on the early side
				// (< end) waits for today's end.
				var allowedWall = quietStartMinutes > quietEndMinutes && minuteOfDay >= quietStartMinutes
						? zoned.Date.PlusDays(1).At(endWall)
						: zoned.Date.At(endWall);

				// Ambiguous local times (fall-back overlap) resolve to the later instant; skipped local
				// times (spring-forward gap) resolve to the first instant after the gap — deterministically
				// the first allowed time at or after the window end.
				var forwardShifted = Resolvers.CreateMappingResolver(
						Resolvers.ReturnLater,
						Resolvers.ReturnStartOfIntervalAfter);
				var allowed = zone.ResolveLocal(allowedWall, forwardShifted);
				if (allowed.ToInstant() <= zoned.ToInstant())
				{
						// Defensive: never defer to the past (a pathological zone transition could collapse
						// the window end onto the due instant) — step to the next day's window end instead.
						allowed = zone.ResolveLocal(zoned.Date.PlusDays(1).At(endWall), forwardShifted);
				}

				return allowed.ToInstant().ToDateTimeOffset();
		}

		private static bool InWindow(int minuteOfDay, int quietStartMinutes, int quietEndMinutes) =>
				quietStartMinutes < quietEndMinutes
						? minuteOfDay >= quietStartMinutes && minuteOfDay < quietEndMinutes
						: minuteOfDay >= quietStartMinutes || minuteOfDay < quietEndMinutes;
}
