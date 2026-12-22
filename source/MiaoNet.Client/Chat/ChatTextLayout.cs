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

    public float MaxWidth { get; }

    public ChatTextLayout(ChatText text, float lineHeight, Func<string, float> measureWidth,
        float maxWidth = float.PositiveInfinity, Func<string, string>? prepare = null)
    {
        LineHeight = lineHeight;
        MaxWidth = maxWidth;
        var builder = new Builder(measureWidth, maxWidth);
        bool previousWasCr = false;
        foreach (var segment in text.Segments)
        {
            string value = prepare?.Invoke(segment.Text) ?? segment.Text;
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
                    builder.Append(new ChatTextSegment(segment.Style, segment.Color, value[start..end]));
                previousWasCr = end < value.Length && value[end] == '\r';
                if (end == value.Length)
                    break;
                builder.EndLine();
                start = end + 1;
            }
        }

        if (builder.Widths.Count != 0 || builder.Runs.Count != 0 || float.IsFinite(maxWidth))
            builder.EndLine();
        lineWidths = builder.Widths.DrainToImmutable();
        Runs = builder.Runs.DrainToImmutable();
        Width = lineWidths.IsEmpty ? 0f : lineWidths.Max();
    }

    private sealed class Builder
    {
        public readonly ImmutableArray<float>.Builder Widths = ImmutableArray.CreateBuilder<float>();
        public readonly ImmutableArray<Run>.Builder Runs = ImmutableArray.CreateBuilder<Run>();
        private readonly Func<string, float> measure;
        private readonly float limit;
        private int lineStart;
        private float x;

        public Builder(Func<string, float> measure, float limit)
        {
            this.measure = measure;
            this.limit = limit;
        }

        public void Append(ChatTextSegment segment)
        {
            if (float.IsFinite(limit) && Runs.Count == lineStart)
            {
                string trimmed = segment.Text.TrimStart();
                if (trimmed.Length == 0)
                    return;
                segment = new ChatTextSegment(segment.Style, segment.Color, trimmed);
            }
            float width = measure(segment.Text);
            Runs.Add(new Run(segment, x, width, Widths.Count));
            x += width;
        }

        public void EndLine()
        {
            if (x > limit)
                WrapLine();
            Widths.Add(x);
            lineStart = Runs.Count;
            x = 0f;
        }

        // A style change is not a word boundary. Only flatten lines that actually overflow.
        private void WrapLine()
        {
            var runs = Runs.Skip(lineStart).ToArray();
            Runs.Count = lineStart;
            x = 0f;
            string text = string.Concat(runs.Select(run => run.Segment.Text));
            int length = text.Length;
            int runIndex = 0;
            int runStart = 0;
            int first = 0;
            while (first < length)
            {
                int end = FindFit(first);
                if (end < length)
                {
                    int word = end;
                    while (word > first && !char.IsWhiteSpace(text[word]))
                        word--;
                    if (word > first)
                        end = word;
                }
                int next = end;
                while (end > first && char.IsWhiteSpace(text[end - 1]))
                    end--;
                while (next < length && char.IsWhiteSpace(text[next]))
                    next++;
                x = Slice(first, end, emit: true);
                first = next;
                if (first < length)
                {
                    Widths.Add(x);
                    x = 0f;
                    while (runStart + runs[runIndex].Segment.Text.Length <= first)
                        runStart += runs[runIndex++].Segment.Text.Length;
                }
            }

            // Grow the probe from one grapheme so a long message never measures its whole tail per line.
            int FindFit(int start)
            {
                int low = start + 1;
                int high = length + 1;
                while (low + 1 < high)
                {
                    int probe = high > length ? Math.Min(length, start + 2 * (low - start)) : (low + high) / 2;
                    if (Slice(start, probe, emit: false) <= limit)
                        low = probe;
                    else
                        high = probe;
                }
                return low;
            }

            float Slice(int start, int stop, bool emit)
            {
                float width = 0f;
                int offset = runStart;
                for (int i = runIndex; offset < stop; i++)
                {
                    var run = runs[i];
                    var segment = run.Segment;
                    int length = segment.Text.Length;
                    string part = segment.Text[Math.Max(start - offset, 0)..Math.Min(stop - offset, length)];
                    float advance = part.Length == length ? run.Width : measure(part);
                    if (emit)
                        Runs.Add(new Run(new ChatTextSegment(segment.Style, segment.Color, part), width, advance, Widths.Count));
                    width += advance;
                    offset += length;
                }
                return width;
            }
        }
    }

    public float GetX(Run run, float justify)
        => run.X - lineWidths[run.Line] * justify;

    public float GetY(Run run, float justify)
        => run.Line * LineHeight - Height * justify;
}
