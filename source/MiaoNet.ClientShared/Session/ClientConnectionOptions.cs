using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public sealed record ClientConnectionOptions(
    string Host,
    int Port,
    HandshakeData Handshake,
    bool CheckRevocation,
    TimeSpan ConnectTimeout,
    TimeSpan IdleTimeout
)
{
    /// <summary>Reports establishment stages on the session thread.</summary>
    public Action<ConnectionEstablishStage>? StageChanged { get; init; }

    public static TimeSpan DefaultConnectTimeout => TimeSpan.FromSeconds(15);

    public static TimeSpan DefaultIdleTimeout => TimeSpan.FromSeconds(30);
}
