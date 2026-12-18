using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

[Tracked]
internal sealed class GhostDetachedHoldable : MiaoNetGhostEntity
{
    private readonly Sprite sprite;
    public int ID { get; }
    public HoldableType Type { get; }
    public Vector2 FramePosition { get; private set; }

    public GhostDetachedHoldable(MiaoNetGhost owner, DetachedHoldableInfo item)
    {
        ID = item.ID;
        Type = item.Type;
        Tag |= owner.Tag;
        Depth = Depths.Player + 2;
        Add(sprite = GFX.SpriteBank.Create(Type == HoldableType.Jelly ? "glider" : "theo_crystal"));
        sprite.Active = false;
        if (Type == HoldableType.Theo)
            sprite.Scale.X = -1f;
    }

    public void Apply(DetachedHoldableInfo item)
    {
        Position = FramePosition = item.Position;
        sprite.Color = Color.White * (item.Opacity / 255f);
        if (Type == HoldableType.Jelly)
        {
            if (sprite.Has(item.Animation))
            {
                sprite.Play(item.Animation);
                sprite.SetAnimationFrame(item.AnimationFrame);
            }
            sprite.Scale = item.Scale;
            sprite.Rotation = item.Rotation;
        }
    }

    public override void GhostRender()
    {
        if (Type == HoldableType.Jelly)
            sprite.DrawSimpleOutline();
        BaseRender();
    }
}
