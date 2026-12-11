namespace Celeste.Mod.MiaoNet;

[Tracked(inherited: true)]
public abstract class MiaoNetHudEntity : MiaoNetEntity
{
    protected MiaoNetHudEntity(bool isSelf)
    {
        IsSelf = isSelf;
        Tag = MiaoNetTag.Hud;
    }

    public sealed override void Render()
    {
        if (IsSelf)
            HudRender();
    }

    public abstract void HudRender();

    public virtual void HudRender(float opacity) 
        => HudRender();

    public abstract Vector2 HudCenter { get; }
}
