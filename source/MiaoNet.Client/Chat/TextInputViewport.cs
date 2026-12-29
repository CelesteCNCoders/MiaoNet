namespace Celeste.Mod.MiaoNet;

internal readonly record struct TextInputView(int Start, int End, float CaretOffset);

internal sealed class TextInputViewport
{
    private int start;
    private TextInputLayout? layout;
    private float availableWidth;
    private float scale;
    private TextInputView view;

    public void Reset()
    {
        start = 0;
        layout = null;
    }

    public TextInputView Update(
        TextInputLayout layout,
        float availableWidth,
        float scale,
        Func<string, float> measure,
        out bool recalculated
    )
    {
        availableWidth = Math.Max(0f, availableWidth);
        bool resized = this.availableWidth != availableWidth || this.scale != scale;
        recalculated = !ReferenceEquals(this.layout, layout) || resized;
        if (!recalculated)
            return view;

        this.layout = layout;
        this.availableWidth = availableWidth;
        this.scale = scale;
        int caret = layout.Caret;
        start = Math.Min(start, caret);

        float Width(int from, int to) => layout.Measure(from, to, measure) * scale;

        while (start < caret && Width(start, caret) > availableWidth)
            start++;

        int end = caret;
        while (end < layout.Length && Width(start, end + 1) <= availableWidth)
            end++;

        view = new TextInputView(start, end, Width(start, caret));
        return view;
    }
}
