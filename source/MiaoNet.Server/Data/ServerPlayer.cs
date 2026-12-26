using System.Diagnostics;
using MiaoNet.Shared;

namespace MiaoNet.Server;

[DebuggerDisplay("{Info} at {Location}")]
public sealed class ServerPlayer
{
    private readonly TokenBucket fireworksTokenBucket;

    internal IPlayerEndpoint Endpoint { get; }
    internal FrameAccumulator Frames { get; } = new();
    internal long ViewRevision { get; set; }

    public ServerChannel Channel { get; internal set; }

    public int ID { get; }

    public PlayerInfo Info { get; }

    public override string ToString() => $"{Info}(id: {ID})";

    public PlayerLocation Location { get; internal set; }

    public PlayerState? State { get; internal set; }

    public PlayerGraphicsInfo? GraphicsInfo { get; internal set; }

    public PlayerGlobalFlags GlobalFlags { get; internal set; }

    internal ServerPlayer(ServerChannel channel, int id, PlayerInfo info, IPlayerEndpoint endpoint)
    {
        fireworksTokenBucket = new(500, 500 * 3);
        Channel = channel;
        ID = id;
        Info = info;
        Endpoint = endpoint;
        Location = PlayerLocation.Empty;
    }

    // no concurrent needed
    public bool TryConsumeFireworksToken()
        => fireworksTokenBucket.TryConsume();
}
