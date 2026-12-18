using System.Diagnostics;
using Microsoft.Xna.Framework;

namespace Celeste.Mod.MiaoNet;

internal sealed class DelayedConnectComponent : GameComponent
{
    private readonly Stopwatch timer = Stopwatch.StartNew();
    private readonly TimeSpan delay;

    public DelayedConnectComponent(Game game, TimeSpan delay) : base(game)
    {
        this.delay = delay;
    }

    public override void Update(GameTime gameTime)
    {
        if (timer.Elapsed < delay)
            return;

        Game.Components.Remove(this);
        MiaoNetModule.Instance.MiaoNetContext.Connect();
    }
}
