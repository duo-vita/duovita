using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace DuoVita.Application;

/// <summary>
/// Deterministic server-side input safety filters (FR-103). Classes and patterns are configuration
/// (<see cref="ChapterCommunicationOptions.FilterClasses"/>); a match is reported by its stable
/// pattern id and message content is NEVER included in telemetry or logs.
/// </summary>
public static class ChapterSafetyFilters
{
		private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(200);

		// Compiled per options INSTANCE (reference identity): the same host options are reused on every
		// send, so the regexes compile exactly once instead of per message. Configuration changes arrive
		// with host restarts; mutating a live options object is not a supported scenario.
		private static readonly ConcurrentDictionary<ChapterCommunicationOptions, Dictionary<string, CompiledFilterClass>>
				CompiledCache = new();

		/// <summary>Returns the matched pattern id for the body, or null when the body is allowed.</summary>
		public static string? Match(string body, ChapterCommunicationOptions options)
		{
				var classes = CompiledCache.GetOrAdd(options, static opts =>
						opts.FilterClasses.Count == 0
								? Compile(ChapterCommunicationOptions.DefaultFilterClasses())
								: Compile(opts.FilterClasses));

				foreach (var candidate in classes.Values)
				{
						foreach (var pattern in candidate.Patterns)
						{
								if (pattern.IsMatch(body))
								{
										return candidate.PatternId;
								}
						}
				}

				return null;
		}

		private static Dictionary<string, CompiledFilterClass> Compile(IEnumerable<SafetyFilterClass> classes)
		{
				var compiled = new Dictionary<string, CompiledFilterClass>(StringComparer.Ordinal);
				foreach (var filterClass in classes)
				{
						if (string.IsNullOrWhiteSpace(filterClass.PatternId))
						{
								throw new InvalidOperationException("Every safety filter class requires a stable pattern id.");
						}

						compiled[filterClass.PatternId] = new CompiledFilterClass(
								filterClass.PatternId,
								filterClass.Patterns
										.Select(pattern => new Regex(pattern, RegexOptions.CultureInvariant, MatchTimeout))
										.ToList());
				}

				return compiled;
		}

		private sealed record CompiledFilterClass(string PatternId, List<Regex> Patterns);
}
