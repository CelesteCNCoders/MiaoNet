using System.Diagnostics;
using MiaoNet.Shared;

namespace MiaoNet.Server;

[DebuggerDisplay("{Info} at {Location}")]
public sealed class ServerPlayer
{
    private readonly TokenBucket fireworksTokenBucket;

    internal IPlayerEndpoint Endpoint { get; }

    public ServerChannel Channel { get; internal set; }

    public int ID { get; }

    public PlayerInfo Info { get; }

    public LanguageCode LanguageCode { get; }

    public override string ToString() => $"{Info}(id: {ID})";

    public PlayerLocation Location { get; internal set; }

    public PlayerState? State { get; internal set; }

    public PlayerGraphicsInfo? GraphicsInfo { get; internal set; }

    public PlayerGlobalFlags GlobalFlags { get; internal set; }

    internal ServerPlayer(ServerChannel channel, int id, PlayerInfo info, LanguageCode languageCode, IPlayerEndpoint endpoint)
    {
        fireworksTokenBucket = new(
            PlayerLimits.FireworksTokenIntervalMilliseconds,
            PlayerLimits.FireworksBurstCapacity
        );
        Channel = channel;
        ID = id;
        Info = info;
        LanguageCode = languageCode;
        Endpoint = endpoint;
        Location = PlayerLocation.Empty;
    }

    // no concurrent needed
    public bool TryConsumeFireworksToken()
        => fireworksTokenBucket.TryConsume();
}
