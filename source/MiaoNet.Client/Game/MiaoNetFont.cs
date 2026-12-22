using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Celeste.Mod.MiaoNet;

public static class MiaoNetFont
{
    private const MethodImplOptions MioAI = MethodImplOptions.AggressiveInlining;

    // use en font first, if not found, then fallback to zhs font
    // will everest support pixel font fallbacking?
    public static PixelFont ENZhsFont { get; }

    public static float ENZhsBaseSize { get; }

    public static PixelFontSize ENZhsFontSize => ENZhsFont.Get(ENZhsBaseSize);

    public static int ENZhsLineHeight => ENZhsFontSize.LineHeight;

    private static readonly ChatTextDecorationMetrics Decorations;

    static MiaoNetFont()
    {
        // don't trigger cctor call too early...
        if (Dialog.Languages is { Count: 0 })
            throw new InvalidOperationException();

        // we also prevent the game from unloading schinese font textures
        // see MiaoNetModule.LanguageSelectUI_SetNextLanguage
        Language langEN = Dialog.Languages["english"];
        Language langZhs = Dialog.Languages["schinese"];
        Fonts.Load(langZhs.FontFace); // schinese is not always loaded
        ENZhsBaseSize = langEN.FontFaceSize;
        PixelFont font = SimpleMergeFont(langEN.Font, langZhs.Font);
        ENZhsFont = font;

        // PixelFont omits OpenType decoration metrics. Use one set of glyph landmarks for all scripts.
        var glyphs = ENZhsFontSize.Characters;
        var x = glyphs['x'];
        var g = glyphs['g'];
        Decorations = new ChatTextDecorationMetrics(x.YOffset, x.Texture.Height, g.YOffset + g.Texture.Height);
    }

    private static PixelFont SimpleMergeFont(PixelFont first, PixelFont second)
    {
        PixelFont font = new("MiaoNetFont");
        font.managedTextures = first.managedTextures.Union(second.managedTextures).ToList();
        foreach (var size in second.Sizes)
        {
            PixelFontSize sizeClone = new()
            {
                LineHeight = size.LineHeight,
                Outline = size.Outline,
                Size = size.Size
            };
            sizeClone.Characters = new(size.Characters);
            font.Sizes.Add(sizeClone);
        }
        foreach (var size in first.Sizes)
        {
            var pixelFontSize = font.Sizes.FirstOrDefault(s => s.Size == size.Size);
            if (pixelFontSize is null)
                continue;
            foreach (var pair in size.Characters)
                pixelFontSize.Characters[pair.Key] = pair.Value;
        }
        return font;
    }

    // we just want to make these methods like macros instead of methods
    // so mark them with AggressiveInlining

    [MethodImpl(MioAI)]
    public static void Draw(string text, Vector2 position, Vector2 justify, Vector2 scale, Color color)
        => ENZhsFont.Draw(ENZhsBaseSize, text, position, justify, scale, color);

    [MethodImpl(MioAI)]
    public static void DrawOutline(
        string text, Vector2 position,
        Vector2 justify, Vector2 scale,
        Color color,
        float stroke, Color strokeColor
    )
    {
        float alpha = (color.A / 255f);
        alpha = MathF.Pow(alpha, 3f);
        ENZhsFont.DrawOutline(ENZhsBaseSize, text, position, justify, scale, color, stroke, strokeColor * alpha);
    }

    [MethodImpl(MioAI)]
    public static void DrawOutline(
        string text, Vector2 position,
        Vector2 justify, Vector2 scale,
        Color color
    )
    {
        float alpha = (color.A / 255f);
        alpha = MathF.Pow(alpha, 3f);
        ENZhsFont.DrawOutline(
            ENZhsBaseSize, text, position,
            justify, scale, color,
            2f, Color.Black * alpha
        );
    }

    [MethodImpl(MioAI)]
    public static void DrawOutline(string text, Vector2 position, Color color)
        => DrawOutline(text, position, Vector2.Zero, Vector2.One, color);

    [MethodImpl(MioAI)]
    public static void DrawOutlineBottomCentered(string text, Vector2 position, Vector2 scale, Color color)
        => DrawOutline(text, position, new Vector2(0.5f, 1.0f), scale, color);

    [MethodImpl(MioAI)]
    public static Vector2 Measure(string text)
        => ENZhsFontSize.Measure(text);

    [MethodImpl(MioAI)]
    public static bool CanRender(int character)
        => ENZhsFontSize.Characters.ContainsKey(character);

    private static Color DrawSegment(ChatTextSegment segment, Vector2 position, Vector2 justify, Vector2 scale, float alpha)
    {
        var color = segment.Color * alpha;
        if (segment.Style.HasFlag(ChatTextStyle.Outline))
            DrawOutline(segment.Text, position, justify, scale, color);
        else
            Draw(segment.Text, position, justify, scale, color);
        return color;
    }

    private static ChatTextLayout Layout(ChatText text)
        => text.FontLayout ??= new ChatTextLayout(text, ENZhsLineHeight, static value => Measure(value).X);

    public static float Measure(ChatText text) => MeasureSize(text).X;

    public static Vector2 MeasureSize(ChatText text)
    {
        if (text.Segments.IsEmpty)
            return Vector2.Zero;
        if (text.CanDrawDirectly)
        {
            if (text.DirectSize is (float width, float height))
                return new Vector2(width, height);
            var size = Measure(text.Segments[0].Text);
            text.DirectSize = (size.X, size.Y);
            return size;
        }

        var layout = Layout(text);
        return new Vector2(layout.Width, layout.Height);
    }

    public static void Draw(ChatText text, Vector2 position, float yJustify, Vector2 scale, float alpha)
        => Draw(text, position, new Vector2(0f, yJustify), scale, alpha);

    /// <summary>Horizontal justification applies to each line; vertical justification applies to the entire block.</summary>
    public static void Draw(ChatText text, Vector2 position, Vector2 justify, Vector2 scale, float alpha)
    {
        if (text.Segments.IsEmpty)
            return;
        if (text.CanDrawDirectly)
        {
            DrawSegment(text.Segments[0], position, justify, scale, alpha);
            return;
        }

        Draw(Layout(text), position, justify, scale, alpha);
    }

    internal static ChatTextLayout Layout(ChatText text, float maxWidth)
        => new(text, ENZhsLineHeight, static value => ENZhsFontSize.orig_Measure(value).X,
            maxWidth, static value => Emoji.Apply(value));

    internal static void Draw(ChatTextLayout layout, Vector2 position, Vector2 justify, Vector2 scale, float alpha)
    {
        var (underlineTop, strikeTop, thickness) = Decorations.Scale(scale.Y);
        foreach (var run in layout.Runs)
        {
            var segment = run.Segment;
            var origin = position + new Vector2(layout.GetX(run, justify.X), layout.GetY(run, justify.Y)) * scale;
            var color = DrawSegment(segment, origin, Vector2.Zero, scale, alpha);

            if ((segment.Style & (ChatTextStyle.Underscore | ChatTextStyle.Strikethrough)) == 0)
                continue;

            // Snap endpoints rather than widths so adjacent colors share a pixel boundary.
            float left = MathF.Round(origin.X);
            float width = MathF.Round(origin.X + run.Width * scale.X) - left;
            if (segment.Style.HasFlag(ChatTextStyle.Underscore))
                Monocle.Draw.Rect(left, MathF.Round(origin.Y + underlineTop), width, thickness, color);
            if (segment.Style.HasFlag(ChatTextStyle.Strikethrough))
                Monocle.Draw.Rect(left, MathF.Round(origin.Y + strikeTop), width, thickness, color);
        }
    }
}
