namespace Celeste.Mod.MiaoNet;

// All ranges in a layout refer to displayed text. Only the two navigation
// distances are in source characters, for TextBuffer.MoveCaretForward/Backward.
internal sealed class TextInputLayout
{
    private readonly List<Run> runs = new(3);
    public IReadOnlyList<Run> Runs => runs;
    public int Length { get; }
    public int Caret { get; }
    public int LeftStep { get; }
    public int RightStep { get; }

    public TextInputLayout(
        string before, string after, string? composition, int compositionCaret,
        Func<string, string> applyEmoji
    )
    {
        string left = applyEmoji(before);
        string right = applyEmoji(after);
        composition ??= string.Empty;
        Caret = left.Length + Math.Clamp(compositionCaret, 0, composition.Length);
        Length = left.Length + composition.Length + right.Length;

        // A colon at the caret disappears only if Everest consumed a complete emoji.
        LeftStep = before.EndsWith(':') && !left.EndsWith(':')
            ? before.Length - before.LastIndexOf(':', before.Length - 2)
            : 1;
        RightStep = after.StartsWith(':') && !right.StartsWith(':')
            ? after.IndexOf(':', 1) + 1
            : 1;

        // Keep the two sides separate even when the composition is empty.
        // Everest also applies emoji when measuring and drawing strings.
        runs.Add(new(0, left, false));
        runs.Add(new(left.Length, composition, true));
        runs.Add(new(left.Length + composition.Length, right, false));
    }

    public float Measure(int start, int end, Func<string, float> measure)
    {
        float width = 0;
        foreach (Run run in runs)
        {
            string part = run.Slice(start, end);
            if (part.Length > 0)
                width += measure(part);
        }
        return width;
    }

    public readonly record struct Run(int Start, string Text, bool IsComposition)
    {
        public string Slice(int start, int end)
        {
            int from = Math.Max(0, start - Start);
            int to = Math.Min(Text.Length, end - Start);
            return from < to ? Text[from..to] : string.Empty;
        }
    }
}
