namespace Celeste.Mod.MiaoNet;

public readonly struct TextSpan
{
    public int Start { get; }

    public int Length { get; }

    public int End => Start + Length;

    public TextSpan(int start, int length)
    {
        Start = start;
        Length = length;
    }
}

public interface ITextSpan
{
    TextSpan Span { get; }
}

public static class TextSpanAccessors
{
    extension<T>(T self) where T : ITextSpan
    {
        public int Start => self.Span.Start;

        public int Length => self.Span.Length;

        public int End => self.Span.End;
    }
}
