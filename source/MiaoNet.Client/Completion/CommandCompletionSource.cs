using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class CommandCompletionSource
{
    private const StringComparison sc = StringComparison.OrdinalIgnoreCase;

    private readonly MiaoNetContext context;
    private readonly CommandParser parser;

    public CommandCompletionSource(MiaoNetContext context, CommandParser parser)
    {
        this.context = context;
        this.parser = parser;
    }

    public IEnumerable<Completion>? GetCompletions(string input)
    {
        if (context.ClientState is not { } state)
            return null;

        ParsedChatInput parsed = ChatInputParser.Parse(input, parser.Commands);
        if (parsed.Kind != ChatInputKind.Command)
            return null;

        if (parsed.CommandNameEnd == input.Length)
            return CompleteCommandName(
                parser, input[ChatInputParser.CommandPrefix.Length..parsed.CommandNameEnd]);

        if (parsed.ArgumentAt(input.Length) is not { } argument)
            return null;

        if (argument.SegmentType is null)
            return [];

        string part = input[argument.Start..argument.End];
        return CommandSegmentCompletionResolver.GetCompletions(
            state, parser, argument.SegmentType.Value, part, argument.Length);
    }

    internal static IEnumerable<Completion>? CompleteCommandName(
        CommandParser parser, string fragment)
        => from cmd in parser.Commands
           where cmd.Name.Contains(fragment, sc)
           select new Completion(cmd.Name, cmd.Name, fragment.Length);
}
