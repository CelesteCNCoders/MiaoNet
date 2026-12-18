using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

internal static class ServerTestSession
{
    public static ServerPlayer CreatePlayer(ServerChannel channel, int id)
        => Create(channel, id).Player;

    public static ServerPlayer CreatePlayer(ServerChannel channel, int id, PlayerInfo playerInfo)
        => Create(channel, id, playerInfo).Player;

    public static ServerPlayer CreatePlayer(ServerChannel channel, int id, out Channel<EnvelopedPacket> queue)
        => Create(channel, id, out queue).Player;

    public static ServerSession Create(
        ServerChannel channel,
        int id,
        PlayerInfo? playerInfo = null,
        INetworkConnection? networkConnection = null,
        TimeSpan? disconnectTimeout = null,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask>? packetHandler = null,
        Channel<EnvelopedPacket>? sendChannel = null
    )
        => CreateCore(
            channel,
            id,
            sendChannel ?? Channel.CreateUnbounded<EnvelopedPacket>(),
            playerInfo,
            networkConnection,
            disconnectTimeout,
            packetHandler
        );

    public static ServerSession Create(
        ServerChannel channel,
        int id,
        out Channel<EnvelopedPacket> queue,
        PlayerInfo? playerInfo = null,
        INetworkConnection? networkConnection = null,
        TimeSpan? disconnectTimeout = null,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask>? packetHandler = null,
        Channel<EnvelopedPacket>? sendChannel = null
    )
    {
        queue = sendChannel ?? Channel.CreateUnbounded<EnvelopedPacket>();
        return CreateCore(channel, id, queue, playerInfo, networkConnection, disconnectTimeout, packetHandler);
    }

    private static ServerSession CreateCore(
        ServerChannel channel,
        int id,
        Channel<EnvelopedPacket> queue,
        PlayerInfo? playerInfo,
        INetworkConnection? networkConnection,
        TimeSpan? disconnectTimeout,
        Func<ServerPlayer, PacketEnvelope, IContextualPacket, ValueTask>? packetHandler
    )
        => new(
            networkConnection ?? new TestNetworkConnection(),
            channel,
            id,
            playerInfo ?? new PlayerInfo(id, $"player{id}", string.Empty, string.Empty, Color.White),
            LanguageCode.SChinese,
            NullLoggerFactory.Instance,
            new ServerConnectionOptions(
                disconnectTimeout ?? TimeSpan.FromSeconds(3),
                TimeSpan.FromMilliseconds(2),
                4096
            ),
            packetHandler ?? ((_, _, _) => ValueTask.CompletedTask),
            new MiaoMetricsService(),
            queue
        );

    private sealed class TestNetworkConnection : INetworkConnection
    {
        public string RemoteAddress => "test";
        public Stream Stream { get; } = new MemoryStream();
        public void Shutdown() { }
        public void Dispose() => Stream.Dispose();
    }
}
