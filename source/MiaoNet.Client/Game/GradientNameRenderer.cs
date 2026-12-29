using MiaoNet.ClientShared;
using MiaoNet.Shared;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

internal static class GradientNameRenderer
{
    private readonly record struct Key(PixelFontSize Font, string Text, NameGradient Gradient);

    private sealed record Label(RenderTarget2D Texture, Vector2 Offset) : IDisposable
    {
        public void Dispose() => Texture.Dispose();
    }

    // 原始 RGBA 纹理最多占 24 MiB。单个名称只生成一张纹理，描边与透明度在绘制时应用。
    private static readonly NameTextureCache<Key, Label> cache = new(256, 6 * 1024 * 1024);
    private static GradientMask? mask;
    private static bool failed;

    internal static bool TryDraw(PlayerName name, Vector2 position, Vector2 justify, Vector2 scale, float alpha, bool outline)
    {
        if (failed || name.Gradient is null || name.Text.Length is 0 or > 256 || name.Text.Contains('\n', StringComparison.Ordinal))
            return false;
        float baseSize = MiaoNetFont.ENZhsBaseSize;
        var font = MiaoNetFont.ENZhsFont.Get(baseSize * Math.Max(scale.X, scale.Y));
        var label = cache.FindOrQueue(new(font, name.Text, name.Gradient));
        if (label is null)
            return false;

        scale *= baseSize / font.Size;
        Vector2 start = position - font.Measure(name.FullText) * justify * scale;
        Color tint = Color.White * alpha;
        Color edge = Color.Black * (alpha * alpha * alpha);
        if (name.Avatar.Length != 0)
        {
            if (outline)
                font.DrawOutline(name.Avatar, start, Vector2.Zero, scale, tint, 2f, edge);
            else
                font.Draw(name.Avatar, start, Vector2.Zero, scale, tint);
            start.X += font.Measure(name.Avatar).X * scale.X;
        }

        Vector2 topLeft = start + label.Offset * scale;
        if (outline && !font.Outline)
        {
            for (int y = -2; y <= 2; y += 2)
                for (int x = -2; x <= 2; x += 2)
                    if (x != 0 || y != 0)
                        DrawLabel(topLeft + new Vector2(x, y), edge);
        }
        DrawLabel(topLeft, tint);
        return true;

        void DrawLabel(Vector2 at, Color color)
            => Draw.SpriteBatch.Draw(label.Texture, at, null, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
    }

    // 在引擎清屏前准备。重定向到离屏目标的模组也需要处理队列，结束后恢复原绑定。
    internal static void Prepare()
    {
        if (failed || cache.PendingCount == 0)
            return;

        GraphicsDevice device = Engine.Graphics.GraphicsDevice;
        RenderTargetBinding[] targets = device.GetRenderTargets();
        Viewport viewport = device.Viewport;
        Rectangle scissor = device.ScissorRectangle;
        var blend = device.BlendState;
        var depth = device.DepthStencilState;
        var rasterizer = device.RasterizerState;
        var sampler = device.SamplerStates[0];
        var texture = device.Textures[0];
        try
        {
            if (mask is null)
            {
                mask = new GradientMask(device);
                device.DeviceResetting += OnReset;
            }
            cache.Prepare(4, Create);
        }
        catch (Exception e)
        {
            failed = true;
            Logger.Warn(LT.MiaoNet, $"名称渐变暂时使用首色 ({e.GetType().Name})。");
        }
        finally
        {
            if (targets.Length == 0)
                device.SetRenderTarget(null);
            else
                device.SetRenderTargets(targets);
            device.Viewport = viewport;
            device.ScissorRectangle = scissor;
            device.BlendState = blend;
            device.DepthStencilState = depth;
            device.RasterizerState = rasterizer;
            device.SamplerStates[0] = sampler;
            device.Textures[0] = texture;
        }
    }

    private static (Label?, int) Create(Key key)
    {
        RenderTarget2D? texture = mask!.Create(key.Font, key.Text, key.Gradient, out Vector2 offset);
        return texture is null ? (null, 0) : (new Label(texture, offset), texture.Width * texture.Height);
    }

    private static void OnReset(object? sender, EventArgs args) => Clear();

    internal static void Clear()
    {
        if (mask is not null)
        {
            mask.Device.DeviceResetting -= OnReset;
            mask.Dispose();
            mask = null;
        }
        cache.Clear();
        failed = false;
    }
}
