using MiaoNet.ClientShared;

namespace MiaoNet.NetModSample.DashShooter;

[Tracked]
internal sealed class DashShooterProjectile : Entity
{
    private readonly Action<DashShooterProjectile, Vector2>? onLanded;
    private readonly Sprite sprite;
    private Vector2 velocity;

    public ModSession Session { get; }
    public int ShooterID { get; }
    public int ShotID { get; }

    public DashShooterProjectile(ModSession session, int shooterID, int shotID, Vector2 position, Vector2 velocity, Action<DashShooterProjectile, Vector2>? onLanded)
    {
        Session = session;
        this.velocity = velocity;
        this.onLanded = onLanded;
        ShooterID = shooterID;
        ShotID = shotID;
        Position = position;
        Collider = new Hitbox(8f, 8f, -4f, -4f);
        Depth = Depths.Player - 1;
        Add(sprite = GFX.SpriteBank.Create("badeline_projectile"));
        sprite.CenterOrigin();
        sprite.Play("charge");
    }

    public override void Update()
    {
        base.Update();
        if (!Session.IsConnected)
        {
            RemoveSelf();
            return;
        }

        float deltaTime = Engine.DeltaTime;
        velocity.Y += 600f * deltaTime;
        Position += velocity * deltaTime;
        if (velocity.Y < 0f || !CollideCheck<Solid>(Position + Vector2.UnitY * 2f))
            return;

        velocity = Vector2.Zero;
        onLanded?.Invoke(this, Position);
        RemoveSelf();
    }

}
