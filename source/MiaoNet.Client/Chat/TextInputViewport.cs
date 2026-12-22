namespace Celeste.Mod.MiaoNet;

internal readonly record struct TextInputView(int Start, int End, float CaretOffset);

internal sealed class TextInputViewport
{
    private int start;
    private string? text;
    private int caret;
    private float availableWidth;
    private float scale;
    private TextInputView view;
    private bool dirty = true;

    public void Invalidate()
        => dirty = true;

    public void Reset()
    {
        start = 0;
        dirty = true;
    }

    public TextInputView Update(
        string text,
        int caret,
        float availableWidth,
        float scale,
        Func<string, float> measure,
        out bool recalculated
    )
    {
        caret = Math.Clamp(caret, 0, text.Length);
        availableWidth = Math.Max(0f, availableWidth);
        recalculated = dirty || !ReferenceEquals(this.text, text) || this.caret != caret
            || this.availableWidth != availableWidth || this.scale != scale;
        if (!recalculated)
            return view;

        dirty = false;
        this.text = text;
        this.caret = caret;
        this.availableWidth = availableWidth;
        this.scale = scale;
        start = Math.Clamp(start, 0, caret);

        while (start < caret && Measure(text, start, caret, scale, measure) > availableWidth)
            start++;

        int end = start;
        while (end < text.Length)
        {
            int next = end + 1;
            if (Measure(text, start, next, scale, measure) > availableWidth)
                break;
            end = next;
        }

        view = new TextInputView(start, end, Measure(text, start, caret, scale, measure));
        return view;
    }

    private static float Measure(string text, int start, int end, float scale, Func<string, float> measure)
        => measure(text[start..end]) * scale;
}
