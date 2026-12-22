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
            var worldIds = await readModel.ListLiveWorldIdsAsync(
                session.UserName!,
                Context.ConnectionAborted);

            foreach (var worldId in worldIds)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(worldId));
            }
        }

        await base.OnConnectedAsync();
    }

    public async Task JoinWorld(string worldId)
    {
        var session = SessionContextFactory.Create(Context.User);
        var userName = session.RequireUserName();

        if (session.IsAdmin)
        {
            if (!await readModel.IsLegacyWorldAsync(worldId, Context.ConnectionAborted))
            {
                throw new HubException("Admin live-world monitoring is limited to legacy foundation worlds.");
            }

            await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(worldId));
            return;
        }

        var worldIds = await readModel.ListLiveWorldIdsAsync(userName, Context.ConnectionAborted);
        if (!worldIds.Any(candidate => string.Equals(candidate, worldId, StringComparison.Ordinal)))
        {
            throw new HubException("Only an active participant with current chapter consent may join this world.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupName(worldId));
    }

    public Task LeaveWorld(string worldId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(worldId));

    private static string GroupName(string worldId) => $"world:{worldId}";
}