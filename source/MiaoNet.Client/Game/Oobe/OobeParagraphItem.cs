using Celeste.Mod.UI;

namespace Celeste.Mod.MiaoNet;

/// <summary>
/// An explanation that belongs to a menu: drawn like a <see cref="TextMenu.SubHeader"/>,
/// with explicit line breaks and inline icons for the inputs it mentions.
/// </summary>
internal sealed class OobeParagraphItem : TextMenu.Item
{
    private readonly List<List<OobeParagraphLayout.Atom>> lines;
    private readonly float width;
    private readonly bool topPadding;

    internal OobeParagraphItem(string key, bool topPadding, params OobeParagraphLayout.InlineInput[] inputs)
    {
        this.topPadding = topPadding;
        Selectable = false;

        lines = OobeParagraphLayout.BuildLines(Dialog.Clean(key), inputs);

        float width = 0f;
        foreach (List<OobeParagraphLayout.Atom> line in lines)
            width = Math.Max(width, OobeParagraphLayout.AtomsWidth(line));
        this.width = width;
    }

    public override float LeftWidth() => width;

    public override float RightWidth() => 0f;

    public override float Height()
        => OobeParagraphLayout.LinesHeight(lines) + (topPadding ? 48f : 0f);

    public override void Render(Vector2 position, bool highlighted)
    {
        float alpha = Container.Alpha;

        float left = Container.InnerContent == TextMenu.InnerContentMode.TwoColumn
            ? position.X
            : position.X + (Container.Width - width) * 0.5f;
        float y = position.Y + (topPadding ? 32f : 0f) - OobeParagraphLayout.LinesHeight(lines) * 0.5f;

        foreach (List<OobeParagraphLayout.Atom> line in lines)
        {
            float lineHeight = OobeParagraphLayout.AtomsHeight(line);
            OobeParagraphLayout.DrawAtoms(line, new Vector2(left, y + lineHeight * 0.5f), alpha);
            y += lineHeight;
        }
    }
}
