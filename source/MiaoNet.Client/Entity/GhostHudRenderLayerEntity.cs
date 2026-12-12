using Celeste.Mod.UI;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

public sealed class GhostHudRenderLayerEntity : MiaoNetEntity
{
    private static RenderTarget2D? buffer;

    public GhostHudRenderLayerEntity()
    {
        Tag = MiaoNetTag.Hud;
    }

    public override void Render()
    {
        Level level = SceneAs<Level>();
        var entities = level.Tracker.GetEntitiesTrackIfNeeded<MiaoNetHudEntity>();
        if (entities.Count == 0)
            return;

        var settings = MiaoNetModule.Settings;

        if (!settings.DistanceBasedOpacityPerPixel)
            DisposeBuffer();

        Player? player = level.Tracker.GetEntity<Player>();
        if (settings.DistanceBasedOpacityPerSpriteHud)
        {
            Vector2? playerHudCenter = player is null ? null : level.WorldToScreen(player.Center);
            foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
            {
                if (!entity.IsSelf && entity.Visible)
                {
                    float opacity = playerHudCenter is null
                        ? 1f
                        : GetDistanceOpacity(settings, playerHudCenter.Value, entity.HudCenter);
                    entity.HudRender(opacity);
                }
            }
            return;
        }

        var gd = Engine.Instance.GraphicsDevice;

        EnsureBuffer(gd);

        Draw.SpriteBatch.End();

        var previousTarget = gd.GetRenderTargets()[0].RenderTarget as RenderTarget2D;
        gd.SetRenderTarget(buffer);
        gd.Clear(Color.Transparent);
        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.LinearClamp,
            DepthStencilState.Default,
            RasterizerState.CullNone,
            null,
            SubHudRenderer.DrawToBuffer ? Matrix.Identity : Engine.ScreenMatrix
        );
        foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
        {
            if (!entity.IsSelf && entity.Visible)
                entity.HudRender();
        }
        Draw.SpriteBatch.End();
        gd.SetRenderTarget(previousTarget);

        Effect? effect = null;
        if (settings.DistanceBasedOpacityPerPixel)
        {
            if (player != null)
            {
                effect = MiaoNetGraphics.RadialAlphaMaskEffect;
                effect.Parameters["Dimensions"].SetValue(new Vector2(buffer!.Width, buffer.Height));
                effect.Parameters["CenterPos"].SetValue(level.WorldToScreen(player.Center));
                effect.Parameters["MinAlpha"].SetValue(settings.MinPlayerOpacityValue);
                effect.Parameters["InnerRadius"].SetValue(32f * 6f);
                effect.Parameters["OuterRadius"].SetValue(96f * 6f);
            }
        }

        var target = SubHudRenderer.DrawToBuffer ? (RenderTarget2D)SubHudRenderer.Buffer : null;
        gd.SetRenderTarget(target);
        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.LinearClamp,
            DepthStencilState.Default,
            RasterizerState.CullNone,
            effect,
            SubHudRenderer.DrawToBuffer ? Matrix.Identity : Engine.ScreenMatrix
        );
        Draw.SpriteBatch.Draw(buffer, Vector2.Zero, Color.White);
        Draw.SpriteBatch.End();

        SubHudRenderer.BeginRender();
    }

    private static float GetDistanceOpacity(MiaoNetModuleSettings settings, Vector2 playerHudCenter, Vector2 targetHudCenter)
    {
        float distance = Vector2.Distance(playerHudCenter, targetHudCenter);
        float t = Calc.Clamp((distance - 32f * 6f) / ((96f - 32f) * 6f), 0f, 1f);
        float smooth = t * t * (3f - 2f * t);
        return MathHelper.Lerp(settings.MinPlayerOpacityValue, 1f, smooth);
    }

    public static void DisposeBuffer()
    {
        buffer?.Dispose();
        buffer = null;
    }

    private static void EnsureBuffer(GraphicsDevice gd)
    {
        int width = Celeste.TargetWidth + 2;
        int height = Celeste.TargetHeight + 2;
        if (buffer is null || buffer.IsDisposed || buffer.Width != width || buffer.Height != height)
        {
            buffer?.Dispose();
            buffer = new RenderTarget2D(gd, width, height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.DiscardContents);
        }
    }
}
