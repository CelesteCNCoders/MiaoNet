using Celeste.Mod.UI;

namespace Celeste.Mod.MiaoNet;

public sealed class GhostHudRenderLayerEntity : MiaoNetEntity
{
    public GhostHudRenderLayerEntity()
    {
        Tag = MiaoNetTag.Hud;
    }

    public override void Render()
    {
        Level level = SceneAs<Level>();
        var entities = level.Tracker.GetEntities<MiaoNetHudEntity>();
        if (entities.Count == 0)
            return;

        var settings = MiaoNetModule.Settings;
        Player? player = settings.DistanceBasedOpacity ? level.Tracker.GetEntity<Player>() : null;
        Vector2 playerHudCenter = player is null ? default : level.WorldToScreen(player.Center);

        SubHudRenderer.EndRender();
        SubHudRenderer.BeginRender(sampler: MiaoNetGraphics.HudSampler);
        try
        {
            foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
            {
                if (entity.IsSelf || !entity.Visible)
                    continue;
                if (player is null)
                    entity.HudRender();
                else
                    entity.HudRender(GetDistanceOpacity(settings, playerHudCenter, entity.HudCenter, level.Zoom));
            }

            // Keep local HUD elements above remote players and exempt from distance fading.
            foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
            {
                if (entity.IsSelf && entity.Visible)
                    entity.HudRender();
            }
        }
        finally
        {
            SubHudRenderer.EndRender();
            SubHudRenderer.BeginRender();
        }
    }

    private static float GetDistanceOpacity(MiaoNetModuleSettings settings, Vector2 playerHudCenter, Vector2 targetHudCenter, float zoom)
    {
        float distance = Vector2.Distance(playerHudCenter, targetHudCenter) / zoom;
        float t = Calc.Clamp((distance - 32f * 6f) / ((96f - 32f) * 6f), 0f, 1f);
        float smooth = t * t * (3f - 2f * t);
        return MathHelper.Lerp(settings.MinPlayerOpacityValue, 1f, smooth);
    }
}
