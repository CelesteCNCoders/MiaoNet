using System.Buffers;
using System.Text;
using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed class ChatCompletionProvider : ICompletionProvider
{
    private const StringComparison sc = StringComparison.OrdinalIgnoreCase;

    private readonly MiaoNetContext context;
    private readonly CommandParser parser;

    public ChatCompletionProvider(MiaoNetContext context, CommandParser parser)
    {
        this.context = context;
        this.parser = parser;
    }

    public IEnumerable<Completion>? GetCompletions(string input)
    {
        ClientState? state = context.ClientState;
        if (state is null)
            return null;

        string emojiApplied = Emoji.Apply(input);

        IEnumerable<Completion>? completions;

        completions = GetEmojiCompletions(emojiApplied);
        if (completions is not null)
            return completions;

        completions = GetMentionCompletions(state, input);
        if (completions is not null)
            return completions;

        completions = GetCommandCompletions(state, emojiApplied);
        if (completions is not null)
            return completions;

        return null;
    }

    private IEnumerable<Completion>? GetMentionCompletions(ClientState state, string input)
    {
        int atIndex = ChatFreeTextScanner.FindTrailingMentionStart(input);
        if (atIndex == -1)
            return null;

        string partial = input[(atIndex + 1)..];
        int remove = partial.Length;
        return from p in state.AllPlayers
               let name = p.Info.Name
               where name.Contains(partial, sc)
               select new Completion(name, name, remove);
    }

    private static IEnumerable<Completion>? GetEmojiCompletions(string input)
    {
        int lastColonIndex = input.LastIndexOf(':');
        if (lastColonIndex == -1)
            return null;

        string afterColon = input[(lastColonIndex + 1)..];
        if (!afterColon.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            return null;

        int remove = input.Length - lastColonIndex - 1;
        return from e in Emoji.Registered
               where !e.StartsWith('\0')
               where e.Contains(afterColon, StringComparison.OrdinalIgnoreCase)
               select new Completion(e, $"{(char)(Emoji.Get(e) + Emoji.Start)} {e}", remove, ':', shouldCloseMenu: true);
    }

    private IEnumerable<Completion>? GetCommandCompletions(ClientState state, string input)
    {
        if (!input.StartsWith('/'))
            return null;

        // this impl is ugly but it just works
        bool endsWithSpace = input.EndsWith(' ');
        CommandParser.ParseResult result = parser.Parse(input, out string commandName, out MiaoNetCommand? matchedCommand, out var segments);

        if (!endsWithSpace && segments is null or { Count: 0 })
            return GetCommandNameCompletions(parser, commandName);

        if (matchedCommand is not null)
        {
            int curSegCount = segments!.Count;
            int ind = curSegCount - 1;
            if (endsWithSpace)
                ind++;
            if (ind < matchedCommand.Segments.Count)
            {
                var segType = matchedCommand.Segments[ind];
                string part = ind >= segments.Count ? string.Empty : segments[ind];
                int remove = part.Length;
                switch (segType)
                {
                case CommandSegmentType.Player:
                    return GetPlayerNameCompletions(state.Players.Select(p => p.Value), part);
                case CommandSegmentType.PlayerSameChannel:
                    return GetPlayerNameCompletions(state.SelfChannel.Players, part);
                case CommandSegmentType.PlayerSameMap:
                    return GetPlayerNameCompletions(state.SelfChannel.Players.Where(p =>
                        !state.Self.Location.IsEmpty
                        && !p.Location.IsInDebugMap
                        && p.Location.Map == state.Self.Location.Map), part);
                case CommandSegmentType.Channel:
                    return from pair in state.Channels
                           let c = pair.Value
                           where c.ID != ChannelInfo.PrivateChannelVirtualID && !c.IsPrivate
                           let name = c.Info.Name
                           where name.Contains(part, sc)
                           select new Completion(name, name, remove);
                case CommandSegmentType.CommandName:
                    return GetCommandNameCompletions(parser, part);
                case CommandSegmentType.ChatChannelType:
                    return from c in state.ChatChannels
                           where c.CanSend
                           where c.Key.Contains(part, sc) || c.DisplayName.Contains(part, sc)
                           select new Completion(c.Key, $"{c.Key} ({c.DisplayName})", remove);
                case CommandSegmentType.HereScope:
                    return from scope in HereCommandScope.Values
                           where scope.Contains(part, sc)
                           select new Completion(scope, scope, remove);
                }
            }
        }

        return null;

        static IEnumerable<Completion>? GetCommandNameCompletions(CommandParser parser, string commandName)
            => from cmd in parser.Commands
               where cmd.Name.Contains(commandName, sc)
               || cmd.Aliases?.Any(a => a.Contains(commandName, sc)) == true
               select new Completion(cmd.Name, cmd.Name, commandName.Length);

        static IEnumerable<Completion>? GetPlayerNameCompletions(IEnumerable<OnlinePlayer> players, string part)
            => from p in players
               let i = p.Info
               where i.Name.Contains(part, sc)
               select new Completion(i.Name, i.DisplayName, part.Length);
    }
}
