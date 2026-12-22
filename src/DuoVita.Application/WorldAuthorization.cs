using DuoVita.Contracts;

namespace DuoVita.Application;

/// <summary>Server-side authorization at the application boundary. Every world access passes here.</summary>
public static class WorldAuthorization
{
    public static void EnsureCanRead(WorldView world, SessionContext session)
    {
        session.RequireUserName();
        if (!IsParticipant(world, session.UserName!) || session.IsAdmin)
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Only a participant may access gameplay state.");
        }
    }

    public static void EnsureParticipant(WorldView world, SessionContext session)
    {
        session.RequireUserName();
        if (session.IsAdmin)
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Admin access is read-only for the synthetic demo.");
        }

        if (!IsParticipant(world, session.UserName!))
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Only a participant of this world may perform this action.");
        }
    }

    public static ChapterMembershipSnapshot RequireActiveChapterMember(
        string chapterId,
        string actorUserName,
        ChapterMembershipSnapshot? membership)
    {
        if (membership is null ||
            !string.Equals(membership.ChapterId, chapterId, StringComparison.Ordinal) ||
            !string.Equals(membership.UserName, actorUserName, StringComparison.Ordinal) ||
            !membership.IsActive ||
            !membership.ConsentIsCurrent ||
            !string.Equals(
                membership.ActiveConsentVersion,
                PairInvitationService.ActiveConsentVersion,
                StringComparison.Ordinal))
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Only an active chapter member with current consent and privacy acknowledgement may access this chapter.");
        }

        return membership;
    }

    public static ChapterMembershipSnapshot RequireChapterIdentityForExitRetry(
        string chapterId,
        string actorUserName,
        ChapterMembershipSnapshot? membership)
    {
        if (membership is null ||
            !string.Equals(membership.ChapterId, chapterId, StringComparison.Ordinal) ||
            !string.Equals(membership.UserName, actorUserName, StringComparison.Ordinal) ||
            membership.Status != Domain.MembershipStatus.Exited ||
            membership.ExitedAtUtc is null)
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Only the exited chapter member may retry the recorded exit operation.");
        }

        return membership;
    }

    public static bool IsParticipant(WorldView world, string userName) =>
        world.Participants.Any(participant =>
            string.Equals(participant.UserName, userName, StringComparison.Ordinal));
}
