using System.Collections.Immutable;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatTextLayout
{
    internal readonly struct Run
    {
        public readonly ChatTextSegment Segment;
        public readonly float X;
        public readonly float Width;
        public readonly int Line;

        public Run(ChatTextSegment segment, float x, float width, int line)
        {
            Segment = segment;
            X = x;
            Width = width;
            Line = line;
        }
    }

    private readonly ImmutableArray<float> lineWidths;

    public ImmutableArray<Run> Runs { get; }

    public float Width { get; }

    public float Height => lineWidths.Length * LineHeight;

    public float LineHeight { get; }

    public ChatTextLayout(ChatText text, float lineHeight, Func<string, float> measureWidth)
    {
        LineHeight = lineHeight;
        var widths = ImmutableArray.CreateBuilder<float>();
        var runs = ImmutableArray.CreateBuilder<Run>();
        float x = 0f;
        bool previousWasCr = false;
        foreach (var segment in text.Segments)
        {
            string value = segment.Text;
            int start = 0;
            while (start < value.Length)
            {
                if (previousWasCr && value[start] == '\n')
                {
                    previousWasCr = false;
                    start++;
                    continue;
                }

                int offset = value.AsSpan(start).IndexOfAny('\r', '\n');
                int end = offset < 0 ? value.Length : start + offset;
                if (end > start)
                {
                    var part = new ChatTextSegment(segment.Style, segment.Color, value[start..end]);
                    float width = measureWidth(part.Text);
                    runs.Add(new Run(part, x, width, widths.Count));
                    x += width;
                }

                previousWasCr = end < value.Length && value[end] == '\r';
                if (end == value.Length)
                    break;
                widths.Add(x);
                x = 0f;
                start = end + 1;
            }
        }

        if (widths.Count != 0 || runs.Count != 0)
            widths.Add(x);
        lineWidths = widths.DrainToImmutable();
        Runs = runs.DrainToImmutable();
        Width = lineWidths.IsEmpty ? 0f : lineWidths.Max();
    }

    public float GetX(Run run, float justify)
        => run.X - lineWidths[run.Line] * justify;

    public float GetY(Run run, float justify)
        => run.Line * LineHeight - Height * justify;
}
