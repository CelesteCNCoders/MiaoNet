namespace Celeste.Mod.MiaoNet;

public sealed class GhostHudRenderLayerEntity : MiaoNetEntity
{
    public GhostHudRenderLayerEntity()
    {
        Tag = MiaoNetTag.Hud;
    }

    public override void Render()
    {
        var settings = MiaoNetModule.Settings;


        Level level = SceneAs<Level>();

        var entities = level.Tracker.GetEntities<MiaoNetHudEntity>();
        if (entities.Count == 0)
            return;

        Player? player = level.Tracker.GetEntity<Player>();
        if (player is null || !settings.DistanceBasedOpacity)
        {
            foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
            {
                if (!entity.IsSelf && entity.Visible)
                    entity.HudRender();
            }
            return;
        }
        else
        {
            Vector2 playerHudCenter = level.WorldToScreen(player.Center);
            foreach (MiaoNetHudEntity entity in entities.Cast<MiaoNetHudEntity>())
            {
                if (!entity.IsSelf && entity.Visible)
                {
                    float opacity = GetDistanceOpacity(settings, playerHudCenter, entity.HudCenter, level.Zoom);
                    entity.HudRender(opacity);
                }
            }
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
