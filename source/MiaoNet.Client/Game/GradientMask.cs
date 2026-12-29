using System.Text;
using MiaoNet.Shared;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

/// <summary>使用独立批次合成字形透明度与等距色带。不需要将字形或游戏画面读回 CPU。</summary>
internal sealed class GradientMask : IDisposable
{
    private const int MaxWidth = 4096;
    private const int MaxHeight = 512;
    private readonly SpriteBatch batch;
    private readonly Texture2D horizontal;
    private readonly Texture2D vertical;
    private readonly Color[] pixels = new Color[MaxWidth];
    private readonly List<(MTexture Texture, Vector2 Position)> glyphs = [];
    private readonly BlendState tint = new()
    {
        ColorSourceBlend = Blend.DestinationAlpha,
        ColorDestinationBlend = Blend.Zero,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One
    };

    internal GraphicsDevice Device { get; }

    internal GradientMask(GraphicsDevice device)
    {
        Device = device;
        batch = new SpriteBatch(device);
        horizontal = new Texture2D(device, MaxWidth, 1);
        vertical = new Texture2D(device, 1, MaxHeight);
    }

    private Rectangle Layout(PixelFontSize font, string text)
    {
        glyphs.Clear();
        Rectangle bounds = default;
        int x = 0;
        PixelFontCharacter? previous = null;
        foreach (var rune in Emoji.Apply(text).EnumerateRunes())
        {
            if (previous is not null && previous.Kerning.TryGetValue(rune.Value, out int kerning))
                x += kerning;
            if (!font.Characters.TryGetValue(rune.Value, out var glyph))
            {
                previous = null;
                continue;
            }
            previous = glyph;
            MTexture texture = glyph.Texture;
            Vector2 position = new Vector2(x + glyph.XOffset, glyph.YOffset) + texture.DrawOffset;
            x += glyph.XAdvance;
            if (Rune.IsWhiteSpace(rune) || texture.ClipRect.IsEmpty)
                continue;

            var rect = new Rectangle((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y),
                (int)MathF.Ceiling(texture.ClipRect.Width * texture.ScaleFix),
                (int)MathF.Ceiling(texture.ClipRect.Height * texture.ScaleFix));
            bounds = glyphs.Count == 0 ? rect : Rectangle.Union(bounds, rect);
            glyphs.Add((texture, position));
        }
        return bounds;
    }

    internal RenderTarget2D? Create(PixelFontSize font, string text, NameGradient gradient, out Vector2 offset)
    {
        Rectangle bounds = Layout(font, text);
        int w = bounds.Width, h = bounds.Height;
        // 边缘多留一个透明像素，避免缩放时采样到相邻字形。
        offset = new Vector2(bounds.X - 1, bounds.Y - 1);
        if (w <= 0 || h <= 0 || w > MaxWidth - 2 || h > MaxHeight - 2)
            return null;

        bool across = gradient.Direction == GradientDirection.Horizontal;
        Texture2D ramp = across ? horizontal : vertical;
        int length = across ? w : h;
        for (int i = 0; i < length; i++)
            pixels[i] = gradient.Sample((float)i / Math.Max(1, length - 1));
        Rectangle source = new(0, 0, across ? length : 1, across ? 1 : length);
        ramp.SetData(0, source, pixels, 0, length);

        var target = new RenderTarget2D(Device, w + 2, h + 2, false, SurfaceFormat.Color, DepthFormat.None);
        try
        {
            Device.SetRenderTarget(target);
            Device.Clear(Color.Transparent);
            batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone);
            foreach (var (texture, pos) in glyphs)
            {
                batch.Draw(texture.Texture.Texture_Safe, pos - offset, texture.ClipRect, Color.White,
                    0f, Vector2.Zero, texture.ScaleFix, SpriteEffects.None, 0f);
            }
            batch.End();
            batch.Begin(SpriteSortMode.Deferred, tint, SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone);
            batch.Draw(ramp, new Rectangle(1, 1, w, h), source, Color.White);
            batch.End();
            return target;
        }
        catch
        {
            Device.SetRenderTarget(null);
            target.Dispose();
            throw;
        }
        finally
        {
            glyphs.Clear();
        }
    }

    public void Dispose()
    {
        batch.Dispose();
        horizontal.Dispose();
        vertical.Dispose();
        tint.Dispose();
    }
}
