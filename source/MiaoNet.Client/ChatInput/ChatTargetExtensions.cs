using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class ChatTargetExtensions
{
    public static IEnumerable<OnlinePlayer> PlayersInScope(this ClientState state, PlayerScopeFilter scope)
        => scope switch
        {
            PlayerScopeFilter.Any => state.Players.Values,
            PlayerScopeFilter.SameChannel => state.SelfChannel.Players,
            PlayerScopeFilter.SameChannelOrSelf => state.SelfChannel.Players.Append(state.Self),
            PlayerScopeFilter.SameMap => state.SelfChannel.Players.Where(p => p.ShouldSyncFrom(state.Self)),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
        };

    public static IEnumerable<OnlineChannel> SendableChannels(this ClientState state)
        => state.Channels.Values.Where(c => c.ID != ChannelInfo.PrivateChannelVirtualID && !c.IsPrivate);
}
