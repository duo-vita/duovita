using DuoVita.Api.Auth;
using DuoVita.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace DuoVita.Api.Hubs;

/// <summary>
/// SignalR hub for live world events. On connect, every authenticated participant is added to the
/// groups of all their worlds; admins join on demand. Explicit JoinWorld re-validates participation.
/// </summary>
[Authorize]
public sealed class WorldsHub(IWorldReadModel readModel) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var session = SessionContextFactory.Create(Context.User);
        if (session.IsAuthenticated && !session.IsAdmin)
        {
            var worlds = await readModel.ListWorldsAsync(
                session.UserName!,
                isAdmin: false,
                Context.ConnectionAborted);

            foreach (var world in worlds)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(world.WorldId));
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinWorld(string worldId)
    {
        var session = SessionContextFactory.Create(Context.User);
        var userName = session.RequireUserName();

        var worlds = await readModel.ListWorldsAsync(userName, session.IsAdmin, Context.ConnectionAborted);
        if (!session.IsAdmin && worlds.All(world => !string.Equals(world.WorldId, worldId, StringComparison.Ordinal)))
        {
            throw new HubException("Only a participant or an admin may join this world.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(worldId));
    }

    public Task LeaveWorld(string worldId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(worldId));

    private static string GroupName(string worldId) => $"world:{worldId}";
}