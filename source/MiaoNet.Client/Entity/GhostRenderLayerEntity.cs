using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

public sealed class GhostRenderLayerEntity : MiaoNetEntity
{
    private readonly bool isHigh;

    public GhostRenderLayerEntity(bool isHigh)
    {
        Tag = MiaoNetTag.Normal;
        Depth = isHigh ? Depths.Top : (Depths.Player + 1);
        this.isHigh = isHigh;
    }

    public override void Render()
    {
        Level level = SceneAs<Level>();

        if (level.Tracker.GetEntities<MiaoNetGhostEntity>().Count == 0)
            return;

        var gd = Engine.Instance.GraphicsDevice;
        var settings = MiaoNetModule.Settings;

        GameplayRenderer.End();

        gd.SetRenderTarget(GameplayBuffers.TempA);
        gd.Clear(Color.Transparent);

        GameplayRenderer.Begin();
        foreach (MiaoNetGhostEntity entity in level.Tracker.GetEntities<MiaoNetGhostEntity>().Cast<MiaoNetGhostEntity>())
        {
            if (!entity.IsSelf && (isHigh ? entity.Depth <= Depth : entity.Depth >= Depth) && entity.Visible)
                entity.GhostRender();
        }
        GameplayRenderer.End();

        Effect? effect = null;
        if (settings.DistanceBasedOpacityEnabled)
        {
            Player? player = level.Tracker.GetEntity<Player>();
            if (player != null)
            {
                effect = MiaoNetGraphics.RadialAlphaMaskEffect;
                // TODO scaling?
                effect.Parameters["Dimensions"].SetValue(new Vector2(320f, 180f));
                effect.Parameters["CenterPos"].SetValue(player.Center - level.Camera.Position);
                effect.Parameters["MinAlpha"].SetValue(settings.MinPlayerOpacityValue);
                effect.Parameters["InnerRadius"].SetValue(32f);
                effect.Parameters["OuterRadius"].SetValue(96f);
            }
        }

        gd.SetRenderTarget(GameplayBuffers.Gameplay);
        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.PointClamp,
            DepthStencilState.None,
            RasterizerState.CullNone,
            effect,
            level.Camera.Matrix
        );
        Draw.SpriteBatch.Draw(GameplayBuffers.TempA, level.Camera.Position, Color.White * settings.PlayerOpacityValue);
        Draw.SpriteBatch.End();

        GameplayRenderer.Begin();
    }
}
