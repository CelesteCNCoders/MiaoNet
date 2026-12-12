namespace Celeste.Mod.MiaoNet;

public enum ChatInputKind : byte
{
    FreeText,
    Command
}

public sealed class ParsedChatInput
{
    public string Text { get; }

    public ChatInputKind Kind { get; }

    /// <summary>The command name without the prefix, or empty for plain text.</summary>
    public string CommandName { get; }

    /// <summary>Exclusive end index of the command name, prefix included.</summary>
    public int CommandNameEnd { get; }

    /// <summary>The matched command, or <see langword="null"/> when none.</summary>
    public MiaoNetCommand? Command { get; }

    /// <summary>
    /// The arguments in order. Empty for plain text.
    /// Every argument of an unknown command is an overflow argument.
    /// </summary>
    public IReadOnlyList<ParsedArgument> Arguments { get; }

    /// <summary>Classified runs tiling <see cref="Text"/> in order, with no gaps or overlaps.</summary>
    public IReadOnlyList<ChatInputSpan> Runs { get; }

    public IReadOnlyList<ChatInputDiagnostic> Diagnostics { get; }

    private ParsedChatInput(
        string text, ChatInputKind kind, string commandName, int commandNameEnd,
        MiaoNetCommand? command, IReadOnlyList<ParsedArgument> arguments,
        IReadOnlyList<ChatInputSpan> runs, IReadOnlyList<ChatInputDiagnostic> diagnostics
    )
    {
        Text = text;
        Kind = kind;
        CommandName = commandName;
        CommandNameEnd = commandNameEnd;
        Command = command;
        Arguments = arguments;
        Runs = runs;
        Diagnostics = diagnostics;
    }

    internal static ParsedChatInput FreeText(string text, IReadOnlyList<ChatInputSpan> runs)
        => new(
            text, ChatInputKind.FreeText, string.Empty, 0, null,
            Array.Empty<ParsedArgument>(), runs,
            Array.Empty<ChatInputDiagnostic>());

    internal static ParsedChatInput CommandLine(
        string text, string commandName, int commandNameEnd,
        MiaoNetCommand? command, IReadOnlyList<ParsedArgument> arguments,
        IReadOnlyList<ChatInputSpan> runs, IReadOnlyList<ChatInputDiagnostic> diagnostics
    ) => new(
        text, ChatInputKind.Command, commandName, commandNameEnd, command,
        arguments, runs, diagnostics);
}
