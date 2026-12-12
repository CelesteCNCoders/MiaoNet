namespace Celeste.Mod.MiaoNet;

public readonly struct ParsedArgument : ITextSpan
{
    public TextSpan Span { get; }

    /// <summary>The segment declaring what this argument is, or <see langword="null"/> if none.</summary>
    public CommandSegmentType? SegmentType { get; }

    internal ParsedArgument(TextSpan span, CommandSegmentType? segmentType)
    {
        Span = span;
        SegmentType = segmentType;
    }

    /// <summary>Whether the command declares no segment for this position.</summary>
    public bool IsOverflow => SegmentType is null;

    /// <summary>Whether a segment of this type takes free text.</summary>
    public static bool IsFreeTextSegment(CommandSegmentType? segmentType)
        => segmentType is CommandSegmentType.Text or CommandSegmentType.Emote;

    public bool IsFreeText => IsFreeTextSegment(SegmentType);
}
