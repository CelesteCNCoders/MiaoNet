namespace Celeste.Mod.MiaoNet;

[Tracked(inherited: true)]
public abstract class MiaoNetHudEntity : MiaoNetEntity
{
    protected MiaoNetHudEntity(bool isSelf)
    {
        IsSelf = isSelf;
        Tag = MiaoNetTag.Hud;
    }

    // GhostHudRenderLayerEntity draws all HUD entities in a single batch.
    public sealed override void Render() { }

    public abstract void HudRender();

    public virtual void HudRender(float opacity) 
        => HudRender();

    public abstract Vector2 HudCenter { get; }
}
