namespace Celeste.Mod.MiaoNet;

public enum ChatInputDiagnosticKind : byte
{
    UnknownCommand,
    MissingArguments,
    TooManyArguments
}

public readonly struct ChatInputDiagnostic : ITextSpan
{
    public ChatInputDiagnosticKind Kind { get; }

    public TextSpan Span { get; }

    public ChatInputDiagnostic(ChatInputDiagnosticKind kind, int start, int length)
    {
        Kind = kind;
        Span = new TextSpan(start, length);
    }
}
