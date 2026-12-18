using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public sealed partial class MainComponent
{
    private const float DetachedLifetime = 5f;
    private const float DetachedFadeDuration = 0.5f;
    private readonly List<(int ID, Holdable Item, float ReleasedAt)> released = new();
    private int lastReleaseID;

    internal void TrackReleasedHoldable(Holdable item)
    {
        if (item.Entity is not (Glider or TheoCrystal) || item.Entity.Scene is null)
            return;

        released.RemoveAll(entry => entry.Item == item);
        if (released.Count == byte.MaxValue)
            released.RemoveAt(0);
        released.Add((++lastReleaseID, item, item.Entity.Scene.TimeActive));
    }

    private DetachedHoldableInfo[] CaptureDetachedHoldables(Scene scene)
    {
        for (int i = released.Count - 1; i >= 0; i--)
        {
            var entry = released[i];
            if (entry.Item.IsHeld || entry.Item.Entity?.Scene != scene ||
                scene.TimeActive - entry.ReleasedAt >= DetachedLifetime + DetachedFadeDuration)
                released.RemoveAt(i);
        }
        if (released.Count == 0)
            return [];

        var snapshot = new DetachedHoldableInfo[released.Count];
        for (int i = 0; i < released.Count; i++)
        {
            var (id, item, releasedAt) = released[i];
            float fade = (scene.TimeActive - releasedAt - DetachedLifetime) / DetachedFadeDuration;
            var position = item.Entity.Position;
            byte opacity = (byte)(255 * (1f - Math.Clamp(fade, 0f, 1f)));
            if (item.Entity is Glider jelly)
            {
                var sprite = jelly.Get<Sprite>();
                snapshot[i] = new(id, HoldableType.Jelly, position, opacity,
                    sprite.CurrentAnimationID, (ushort)sprite.CurrentAnimationFrame, sprite.Scale, sprite.Rotation);
            }
            else
            {
                snapshot[i] = new(id, HoldableType.Theo, position, opacity);
            }
        }
        return snapshot;
    }
}
