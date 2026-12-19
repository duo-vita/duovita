namespace DuoVita.Domain;

/// <summary>One of exactly two participants sharing a world.</summary>
public sealed record Participant(string UserName, string DisplayNameRu, string DisplayNameEn);
