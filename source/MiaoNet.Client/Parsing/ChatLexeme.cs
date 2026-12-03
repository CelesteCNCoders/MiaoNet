namespace Celeste.Mod.MiaoNet;

public enum ChatLexemeKind : byte
{
    Text,
    Mention,
    Emoji
}

public readonly struct ChatLexeme : ITextSpan
{
    public ChatLexemeKind Kind { get; }

    public TextSpan Span { get; }

    public ChatLexeme(ChatLexemeKind kind, int start, int length)
    {
        Kind = kind;
        Span = new TextSpan(start, length);
    }
}
