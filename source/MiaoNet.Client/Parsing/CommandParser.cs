using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

// TODO: this is a thin wrapper of ChatInputParser, remove it when ready.
public sealed class CommandParser
{
    public enum ParseResult
    {
        Success,
        NoSuchCommand,
        MissingArguments,
        TooManyArguments
    }

    private readonly IReadOnlyCollection<MiaoNetCommand> commandsToMatch;

    public IReadOnlyCollection<MiaoNetCommand> Commands => commandsToMatch;

    public CommandParser(IReadOnlyCollection<MiaoNetCommand> commandsToMatch)
    {
        this.commandsToMatch = commandsToMatch;
    }

    /// <summary>
    /// Parse a command text(i.e. <![CDATA[/w <a player> <some text to whisper>]]>) into
    /// a <paramref name="matchedCommand"/> and <paramref name="segments"/>.
    /// </summary>
    public ParseResult Parse(
        string commandText,
        out string commandName,
        out MiaoNetCommand? matchedCommand,
        out IReadOnlyList<string>? segments
    )
    {
        ParsedChatInput parsed = ChatInputParser.Parse(commandText, commandsToMatch);
        SafeGuard.Assert(parsed.Kind == ChatInputKind.Command);
        commandName = parsed.CommandName;
        matchedCommand = parsed.Command;
        segments = null;

        if (matchedCommand is null)
            return ParseResult.NoSuchCommand;

        string[] splitedArgs = new string[parsed.Arguments.Count];
        for (int i = 0; i < parsed.Arguments.Count; i++)
            splitedArgs[i] = commandText[parsed.Arguments[i].Start..parsed.Arguments[i].End];
        segments = splitedArgs;

        foreach (ChatInputDiagnostic diagnostic in parsed.Diagnostics)
        {
            switch (diagnostic.Kind)
            {
            case ChatInputDiagnosticKind.MissingArguments:
                return ParseResult.MissingArguments;
            case ChatInputDiagnosticKind.TooManyArguments:
                return ParseResult.TooManyArguments;
            }
        }
        return ParseResult.Success;
    }
}
