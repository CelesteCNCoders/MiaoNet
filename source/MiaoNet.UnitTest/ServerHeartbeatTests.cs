using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerHeartbeatTests
{
    [TestMethod]
    public async Task RoundPingsEachPlayerAndBroadcastsLatencyOnlyToItsChannel()
    {
        using ServerState state = new();
        ServerChannel secondChannel = state.CreateNewChannel(new ChannelInfo("second"));
        state.AddChannel(secondChannel);

        ServerPlayer first = CreatePlayer(state, "first", out Peer firstPeer);
        ServerPlayer second = CreatePlayer(state, "second", out Peer secondPeer);
        state.AddPlayer(first);
        state.AddPlayer(second);
        state.PlayerChannelMove(second, second.Channel, secondChannel);

        using ServerHeartbeat heartbeat = CreateHeartbeat(state);

        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(2));
        Task round = heartbeat.RunRoundAsync(cancellation.Token);
        var pings = await ReadPingsAsync(cancellation.Token, firstPeer, secondPeer);
        foreach (var (session, requestID) in pings)
            await session.HandlePacketAsync(PacketEnvelope.ReplyTo(requestID), new PacketPong());
        await round;

        AssertSinglePingData(firstPeer, first.ID);
        AssertSinglePingData(secondPeer, second.ID);
    }

    [TestMethod]
    public async Task RoundBroadcastsOnlyStillOnlinePlayersInTheirCurrentChannels()
    {
        using ServerState state = new();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel secondChannel = state.CreateNewChannel(new ChannelInfo("second"));
        state.AddChannel(secondChannel);
        ServerPlayer moving = CreatePlayer(state, "moving", out Peer movingPeer);
        ServerPlayer removed = CreatePlayer(state, "removed", out Peer removedPeer);
        ServerPlayer staying = CreatePlayer(state, "staying", out Peer stayingPeer);
        state.AddPlayer(moving);
        state.AddPlayer(removed);
        state.AddPlayer(staying);
        using ServerHeartbeat heartbeat = CreateHeartbeat(state);
        Peer joinedPeer;

        using CancellationTokenSource cancellation = new(TimeSpan.FromSeconds(2));
        Task round = heartbeat.RunRoundAsync(cancellation.Token);
        var pings = await ReadPingsAsync(cancellation.Token, movingPeer, removedPeer, stayingPeer);
        using (state.StateLock.AcquireWriteLock())
        {
            state.PlayerChannelMove(moving, main, secondChannel);
            state.RemovePlayer(removed);
            ServerPlayer joined = CreatePlayer(state, "joined", out joinedPeer);
            state.AddPlayer(joined);
        }
        foreach (var (session, requestID) in pings)
            await session.HandlePacketAsync(PacketEnvelope.ReplyTo(requestID), new PacketPong());
        await round;

        AssertSinglePingData(movingPeer, moving.ID);
        AssertSinglePingData(stayingPeer, staying.ID);
        AssertSinglePingData(joinedPeer, staying.ID);
        Assert.IsFalse(removedPeer.Packets.TryRead(out _));
    }

    private static ServerHeartbeat CreateHeartbeat(ServerState state)
        => new(NullLogger<ServerHeartbeat>.Instance, state, TimeSpan.FromHours(1), 1000, new ServerPacketBroadcaster());

    private static void AssertSinglePingData(Peer peer, int playerID)
    {
        Assert.IsTrue(peer.Packets.TryRead(out var frame));
        Assert.IsInstanceOfType<PacketPingData>(frame.Packet);
        Assert.AreEqual(playerID, ((PacketPingData)frame.Packet).Data.Single().playerID);
        Assert.IsFalse(peer.Packets.TryRead(out _));
    }

    private sealed record Peer(ServerSession Session, ChannelReader<EnvelopedPacket> Packets);

    private static ServerPlayer CreatePlayer(ServerState state, string name, out Peer peer)
    {
        ServerSession session = ServerTestSession.Create(
            state.MainChannel,
            state.AllocatePlayerID(),
            out var queue,
            new PlayerInfo(1, name, string.Empty, string.Empty, Color.White)
        );
        peer = new(session, queue.Reader);
        return session.Player;
    }

    private static async Task<List<(ServerSession Session, int RequestID)>> ReadPingsAsync(CancellationToken token, params Peer[] peers)
    {
        List<(ServerSession, int)> pings = [];
        foreach (Peer peer in peers)
        {
            EnvelopedPacket ping = await peer.Packets.ReadAsync(token);
            Assert.IsInstanceOfType<PacketPing>(ping.Packet);
            pings.Add((peer.Session, ping.Envelope.RequestID));
        }
        return pings;
    }
}
