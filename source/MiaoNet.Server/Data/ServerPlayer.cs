using System.Diagnostics;
using MiaoNet.Shared;

namespace MiaoNet.Server;

[DebuggerDisplay("{Info} at {Location}")]
public sealed class ServerPlayer
{
    private const int ModBytesPerMillisecond = 128;
    private readonly TokenBucket fireworksTokenBucket;
    private readonly TokenBucket modTraffic = new(interval: 8, maxStored: 2000);

    internal int[] ProtocolIDs { get; set; } = [];

    internal IPlayerEndpoint Endpoint { get; }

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

    internal bool TryConsumeModTraffic(int payloadSize)
        => modTraffic.TryConsume((payloadSize + ModBytesPerMillisecond - 1) / ModBytesPerMillisecond);
}
