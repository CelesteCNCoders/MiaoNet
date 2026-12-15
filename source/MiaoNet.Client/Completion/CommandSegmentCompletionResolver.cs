using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class CommandSegmentCompletionResolver
{
    private const StringComparison sc = StringComparison.OrdinalIgnoreCase;

    public static IEnumerable<Completion>? GetCompletions(
        ClientState state, CommandParser parser, CommandSegmentType segmentType, string part, int remove)
    {
        switch (segmentType)
        {
        case CommandSegmentType.Player:
        case CommandSegmentType.PlayerSameChannel:
        case CommandSegmentType.PlayerSameChannelOrSelf:
        case CommandSegmentType.PlayerSameMap:
            return GetPlayerNameCompletions(
                state.PlayersInScope(segmentType.ToPlayerScopeFilter()), part, remove);
        case CommandSegmentType.Channel:
            return from c in state.SendableChannels()
                   let name = c.Info.Name
                   where name.Contains(part, sc)
                   select new Completion(name, name, remove);
        case CommandSegmentType.CommandName:
            return CommandNameCompletion.Complete(parser.Commands, part);
        case CommandSegmentType.ChatChannelType:
            return from c in state.ChatChannels
                   where c.CanSend
                   where c.Key.Contains(part, sc) || c.DisplayName.Contains(part, sc)
                   select new Completion(c.Key, $"{c.Key} ({c.DisplayName})", remove);
        case CommandSegmentType.HereScope:
            return from scope in HereCommandScope.Values
                   where scope.Contains(part, sc)
                   select new Completion(scope, scope, remove);
        default:
            return null;
        }
    }

    private static IEnumerable<Completion>? GetPlayerNameCompletions(
        IEnumerable<OnlinePlayer> players, string part, int remove)
        => from p in players
           let i = p.Info
           where i.Name.Contains(part, sc)
           select new Completion(i.Name, i.DisplayName, remove);
}
