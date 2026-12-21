using MiaoNet.ClientShared;

namespace MiaoNet.NetModSample.DashShooter;

[Tracked]
internal sealed class DashShooterExplosion : Entity
{
    private const float Duration = 0.3f;
    private const float Radius = 40f;
    private float elapsed;

    public ModSession Session { get; }

    public DashShooterExplosion(ModSession session, Vector2 position)
    {
        Session = session;
        Position = position;
        Depth = Depths.Top;
    }

    public override void Added(Scene scene)
    {
        base.Added(scene);

        Level level = (Level)scene;
        Audio.Play(SFX.game_10_puffer_splode, Position);
        level.Shake(0.15f);
        level.Displacement.AddBurst(Position, 0.5f, 8f, 56f, 0.8f, Ease.QuadOut, Ease.QuadOut);
        level.Displacement.AddBurst(Position, 0.55f, 24f, 88f, 0.65f, Ease.QuadOut, Ease.QuadOut);
        level.Displacement.AddBurst(Position, 0.6f, 40f, 120f, 0.5f, Ease.QuadOut, Ease.QuadOut);
    }

    public override void Update()
    {
        base.Update();
        if (!Session.IsConnected)
        {
            RemoveSelf();
            return;
        }

        elapsed += Engine.DeltaTime;
        if (elapsed >= Duration)
            RemoveSelf();
    }

    public override void Render()
    {
        float progress = elapsed / Duration;
        float radius = Radius * progress;
        Color color = Color.Orange * (1f - progress);
        Draw.Circle(Position, radius, color, 24);
        Draw.Circle(Position, radius * 0.65f, Color.White * (1f - progress), 16);
    }
}
