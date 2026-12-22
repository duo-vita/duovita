namespace DuoVita.Domain;

/// <summary>Authoritative lifecycle of a versioned first-home chapter.</summary>
public enum ChapterLifecycle
{
		Arrival = 1,
		Wishes = 2,
		Decisions = 3,
		Completed = 4,
		Ended = 5,
}
