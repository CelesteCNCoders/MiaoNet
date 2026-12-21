using System.Globalization;
using Celeste.Mod.ChatInputBox;
using Celeste.Mod.MiaoNet;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.NetModSample.DashShooter;

internal sealed class DashShooterNetwork : IDisposable
{
    internal const float ExplosionRadius = 40f;

    private readonly ModProtocol protocol;
    private readonly IDisposable registration;
    private int nextShotID;

    public DashShooterNetwork()
    {
        protocol = new("MiaoNet.NetModSample.DashShooter", version: 2);
        protocol.Define<ModMessageDashShot>(1, OnProjectileReceived);
        protocol.Define<ModMessageDashExplosion>(2, OnExplosionReceived);
        protocol.Define<ModMessageDashHit>(3, OnHitReceived);
        protocol.Disconnected += OnDisconnected;
        registration = MiaoNetModule.Instance.Network.Register(protocol);
        On.Celeste.Player.DashCoroutine += Player_DashCoroutine;
    }

    public void Dispose()
    {
        On.Celeste.Player.DashCoroutine -= Player_DashCoroutine;
        protocol.Disconnected -= OnDisconnected;
        if (protocol.Session is ModSession session)
            OnDisconnected(session);
        registration.Dispose();
    }

    private System.Collections.IEnumerator Player_DashCoroutine(On.Celeste.Player.orig_DashCoroutine orig, Player self)
    {
        System.Collections.IEnumerator coroutine = orig(self);
        bool fired = false;
        try
        {
            while (coroutine.MoveNext())
            {
                if (!fired && DashShooterModule.Settings.Enabled && self.Scene is Level && self.DashDir != Vector2.Zero)
                {
                    TryFire(self);
                    fired = true;
                }
                yield return coroutine.Current;
            }
        }
        finally
        {
            (coroutine as IDisposable)?.Dispose();
        }
    }

    public void TryFire(Player player)
    {
        ModSession? session = protocol.Session;
        if (session is null)
            return;

        int shotID = ++nextShotID;
        Vector2 direction = player.DashDir.SafeNormalize();
        Vector2 position = player.Center + direction * 12f;
        Vector2 velocity = direction * 240f;
        session.Publish(Audience.Map, new ModMessageDashShot(shotID, position, velocity));
    }

    private static void OnProjectileReceived(MessageContext context, ModMessageDashShot shot)
    {
        if (Engine.Scene is not Level level)
            return;

        Audio.Play(SFX.char_mad_crystaltheo_throw, shot.Position);
        ModSession session = context.Session;
        level.Add(new DashShooterProjectile(
            session,
            context.Sender.ID,
            shot.ShotID,
            shot.Position,
            shot.Velocity,
            context.IsLocal ? OnProjectileLanded : null
        ));
    }

    private static void OnProjectileLanded(DashShooterProjectile projectile, Vector2 position)
    {
        projectile.Session.Publish(Audience.Map, new ModMessageDashExplosion(projectile.ShotID, position));
    }

    private void OnExplosionReceived(MessageContext context, ModMessageDashExplosion explosion)
    {
        if (Engine.Scene is not Level level)
            return;

        ModSession session = context.Session;
        if (!context.IsLocal)
            RemoveProjectile(level, session, context.Sender.ID, explosion.ShotID);
        ShowExplosion(level, session, explosion.Position);
        if (context.IsLocal)
            return;

        Player? localPlayer = level.Tracker.GetEntity<Player>();
        if (localPlayer is null || localPlayer.Dead
            || Vector2.DistanceSquared(localPlayer.Center, explosion.Position) > ExplosionRadius * ExplosionRadius)
            return;

        if (localPlayer.Die(Vector2.Zero, evenIfInvincible: true) is not null)
            session.Publish(Audience.Map, new ModMessageDashHit(context.Sender.ID));
    }

    private void OnHitReceived(MessageContext context, ModMessageDashHit hit)
    {
        if (context.Session.TryGetPlayer(hit.ShooterID, out IModPlayer? shooter))
            AnnounceHit(shooter.Info.Name, context.Sender.Info.Name);
    }

    private static void AnnounceHit(string shooterName, string victimName)
    {
        string text = PFormat.Format(
            CultureInfo.CurrentCulture,
            Dialog.Get("dashshooter_kill_message"),
            shooterName,
            victimName
        );
        MiaoNetModule.Instance.MiaoNetContext.ChatComponent.AddLocalChat(
            new ChatText(ChatText.Parse($"[DashShoot] {text}", Color.Orange)));
    }

    private static void ShowExplosion(Level level, ModSession session, Vector2 position)
        => level.Add(new DashShooterExplosion(session, position));

    private static void RemoveProjectile(Level level, ModSession session, int shooterID, int shotID)
    {
        foreach (DashShooterProjectile projectile in level.Tracker.GetEntities<DashShooterProjectile>().Cast<DashShooterProjectile>().ToArray())
        {
            if (projectile.Session == session && projectile.ShooterID == shooterID && projectile.ShotID == shotID)
            {
                projectile.RemoveSelf();
                return;
            }
        }
    }

    private static void OnDisconnected(ModSession session)
    {
        if (Engine.Scene is not Level level)
            return;

        foreach (DashShooterProjectile projectile in level.Tracker.GetEntities<DashShooterProjectile>().Cast<DashShooterProjectile>().ToArray())
        {
            if (projectile.Session == session)
                projectile.RemoveSelf();
        }

        foreach (DashShooterExplosion explosion in level.Tracker.GetEntities<DashShooterExplosion>().Cast<DashShooterExplosion>().ToArray())
        {
            if (explosion.Session == session)
                explosion.RemoveSelf();
        }
    }
}
