namespace Celeste.Mod.MiaoNet;

public sealed class Fireworks : MiaoNetGhostEntity
{
    public Fireworks(Vector2 position, Color color, float initialSpeed, bool isSelf = false)
        : base(position)
    {
        IsSelf = isSelf;
        Tag = MiaoNetTag.Normal;

        Add(new FireworksComponent(color, initialSpeed));
        Depth = Depths.Top;
    }

    public override void GhostRender()
        => BaseRender();
}
