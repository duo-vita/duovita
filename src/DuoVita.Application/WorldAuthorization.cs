using DuoVita.Contracts;

namespace DuoVita.Application;

/// <summary>Server-side authorization at the application boundary. Every world access passes here.</summary>
public static class WorldAuthorization
{
    public static void EnsureCanRead(WorldView world, SessionContext session)
    {
        session.RequireUserName();
        if (session.IsAdmin)
        {
            return;
        }

        if (!IsParticipant(world, session.UserName!))
        {
            throw new Domain.DomainException(
                Domain.DomainErrorCode.Forbidden,
                "Only participants or an admin may access this world.");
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

    public static bool IsParticipant(WorldView world, string userName) =>
        world.Participants.Any(participant =>
            string.Equals(participant.UserName, userName, StringComparison.Ordinal));
}
