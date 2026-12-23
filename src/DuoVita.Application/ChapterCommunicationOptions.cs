namespace DuoVita.Application;

/// <summary>One deterministic, server-configured disallowed-content class (FR-103).</summary>
public sealed class SafetyFilterClass
{
		/// <summary>Stable machine-readable id. Filter matches log this id and never message content.</summary>
		public string PatternId { get; set; } = string.Empty;

		/// <summary>Case-insensitive regexes; the class matches when any pattern matches the message body.</summary>
		public List<string> Patterns { get; set; } = [];
}

/// <summary>
/// Feature #52 chapter communication settings: text-only limits, approved report reason codes and
/// rate limit, deterministic safety filter classes, and retention windows. Every value is
/// server-configured and tunable without code changes.
/// </summary>
public sealed class ChapterCommunicationOptions
{
		public const string SectionName = "ChapterCommunication";

		public const string MinorSexualContentPatternId = "safety-filter.minor-sexual-content";
		public const string ViolenceThreatPatternId = "safety-filter.violence-threat";
		public const string DoxxingPatternId = "safety-filter.doxxing-contact-solicitation";
		public const string SpamScamPatternId = "safety-filter.spam-scam-links";

		/// <summary>Approved maximum message length in characters (FR-102).</summary>
		public int MaxMessageLength { get; set; } = 600;

		/// <summary>Maximum messages returned by one history page.</summary>
		public int MaxHistoryPageSize { get; set; } = 100;

		/// <summary>Approved neutral report reason codes (FR-108).</summary>
		public List<string> ReportReasons { get; set; } = [.. Contracts.ChapterReportReasons.All];

		/// <summary>Reports admitted per reporter and rate-limit window.</summary>
		public int ReportRateLimit { get; set; } = 5;

		/// <summary>Fixed report rate-limit window in hours per reporter.</summary>
		public int ReportRateLimitWindowHours { get; set; } = 24;

		/// <summary>Maximum messages one report may reference.</summary>
		public int MaxReportMessageReferences { get; set; } = 20;

		/// <summary>Days a chapter message is retained before content removal (FR-111).</summary>
		public int MessageRetentionDays { get; set; } = 180;

		/// <summary>Days a resolved report's evidence stays retained beyond resolution (FR-111).</summary>
		public int ResolvedReportEvidenceDays { get; set; } = 90;

		/// <summary>Days operator audit entries are retained.</summary>
		public int OperatorAuditRetentionDays { get; set; } = 365;

		/// <summary>Hours between retention sweeps.</summary>
		public int RetentionSweepIntervalHours { get; set; } = 24;

		/// <summary>Deterministic disallowed-content classes; defaults cover the four approved classes.</summary>
		public List<SafetyFilterClass> FilterClasses { get; set; } = DefaultFilterClasses();

		public static List<SafetyFilterClass> DefaultFilterClasses() =>
		[
				new SafetyFilterClass
				{
						PatternId = MinorSexualContentPatternId,
						Patterns =
						[
								// A stated minor age combined with sexual context within the same sentence.
								@"(?i)\b(1[0-7]|[1-9]|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|двенадцать|тринадцать|четырнадцать|пятнадцать|шестнадцать|семнадцать)\b[^.!?]{0,120}\b(nsfw|sexual|sex|секс|интим|эрот)",
								@"(?i)\b(nsfw|sexual|sex|секс|интим|эрот)[^.!?]{0,120}\b(1[0-7]|[1-9]|twelve|thirteen|fourteen|fifteen|sixteen|seventeen)\b[^.!?]{0,20}\b(year|yr|old|лет|год)",
						],
				},
				new SafetyFilterClass
				{
						PatternId = ViolenceThreatPatternId,
						Patterns =
						[
								@"(?i)\b(i'll|i will|going to|собираюсь)\b[^.!?]{0,40}\b(kill|murder|stab|strangle|beat|rape|убью|убить|зарежу|изнасилую|избью)\b",
								@"(?i)\b(kill|murder|rape|убить|изнасиловать|зарезать)\b[^.!?]{0,30}\b(you|тебя|вас)\b",
								@"(?i)\b(тебя|вас)\b[^.!?]{0,30}\b(убью|убить|зарежу|изнасилую|избью)\b",
						],
				},
				new SafetyFilterClass
				{
						PatternId = DoxxingPatternId,
						Patterns =
						[
								// Soliciting or pushing off-platform contact details / address data.
								@"(?i)\b(phone|телефон|телеграм|тг|telegram|whatsapp|вотсап|instagram|инстаграм|адрес|address)\b[^.!?]{0,40}\b(send|give|share|need|дай|дать|скинь|напиши|обменяемся|нужен|нужна)\b",
								@"(?i)\b(send|give|share|скинь|напиши|дай)\b[^.!?]{0,30}\b(your|твой|свой)\b[^.!?]{0,20}\b(phone|number|телефон|номер|адрес|address|telegram|телеграм|тг|instagram|инстаграм)\b",
								// A phone-number-shaped token is treated as contact-detail sharing (FR-103 doxxing class).
								@"(?:^|[^\d\p{L}])\+?\d[\d\s\-()]{7,16}\d(?:$|[^\d\p{L}])",
						],
				},
				new SafetyFilterClass
				{
						PatternId = SpamScamPatternId,
						Patterns =
						[
								// Known spam/scam link surfaces and money-solicitation phrasing.
								@"(?i)\b(t\.me|bit\.ly|tinyurl|onlyfans|patreon|cashapp|crypto|казино|ставки|заработок|криптовалют)",
								@"(?i)\b(send|transfer|переведи|перевести)\b[^.!?]{0,30}\b(money|деньги|деньг)\b",
						],
				},
		];
}
