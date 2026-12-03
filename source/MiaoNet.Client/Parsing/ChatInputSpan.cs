namespace Celeste.Mod.MiaoNet;

public enum ChatInputSpanKind : byte
{
    CommandName,
    Separator,
    Text,
    Mention,
    Emoji,
    Argument
}

public readonly struct ChatInputSpan : ITextSpan
{
    public ChatInputSpanKind Kind { get; }

    public TextSpan Span { get; }

    /// <summary>
    /// The declaring segment for an argument span. <see langword="null"/> for an overflow segment.
    /// </summary>
    public CommandSegmentType? SegmentType { get; }

    public ChatInputSpan(ChatInputSpanKind kind, int start, int length, CommandSegmentType? segmentType = null)
    {
        Kind = kind;
        Span = new TextSpan(start, length);
        SegmentType = segmentType;
    }
}
