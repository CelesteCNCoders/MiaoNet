using System.Threading.Channels;
using Celeste.Mod.MiaoNet;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerConcurrentFrameTests
{
    private const int Rounds = 12;
    private const int Frames = 24;

    [TestMethod]
    public Task RoomChangesPreserveContinuousDeltasForEveryPeer()
        => RunAsync((id, round) => new("shared", AreaMode.Normal, $"room-{(id + round) % 4}"));

    [TestMethod]
    public Task OppositeMapTransfersResumeFromTheReceivedSnapshot()
        => RunAsync((id, round) => new($"map-{(id + round) % 2}", AreaMode.Normal, "room"));

    [TestMethod]
    public Task DebugObserversReceiveFramesButNeverBecomeFrameSources()
        => RunAsync((id, round) => new("shared", AreaMode.Normal, round > 0 && (id + round) % 3 == 0 ? "" : $"room-{round}"));

    [TestMethod]
    [TestCategory("Stress")]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(12)]
    public Task MixedMapTrafficWith300Players(int roundsPerWave)
        => RunAsync((id, round) =>
        {
            int home = (id - 1) % 12;
            int group = (id - 1) / 12;
            int map = group % 3 == 0 ? home : (home + round) % 12;
            string room = round > 0 && (group + round) % 7 == 0 ? "" : $"room-{round % 4}";
            return new($"map-{map}", AreaMode.Normal, room);
        }, count: 300, roundsPerWave: roundsPerWave);

    private static async Task RunAsync(Func<int, int, PlayerLocation> location, int count = 64, int roundsPerWave = 3)
    {
        using ServerState server = new();
        ServerFrameDistributor distributor = new(server);
        ServerPacketProcessor processor = new(NullLogger<ServerPacketProcessor>.Instance,
        [
            new ServerPlayerLocationPacketHandler(NullLogger<ServerPlayerLocationPacketHandler>.Instance, server, new()),
            new ServerPlayerFramePacketHandler(NullLogger<ServerPlayerFramePacketHandler>.Instance, distributor)
        ]);
        MiaoMetricsService metrics = new();
        var ids = Enumerable.Range(1, count).ToArray();
        var scripts = ids.ToDictionary(id => id, id => BuildScript(id, location).ToArray());
        var expected = scripts.ToDictionary(p => p.Key, p => p.Value.OfType<PacketPlayerLocationChanged>().ToArray());
        var queues = ids.ToDictionary(id => id, _ => Channel.CreateUnbounded<EnvelopedPacket>());
        foreach (int id in ids)
        {
            ServerSession session = new(new TestConnection(), server.MainChannel, server.AllocatePlayerID(),
                new(id, $"player{id}", "", "", Color.White), NullLoggerFactory.Instance,
                new(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(2), 4096), (_, _, _) => ValueTask.CompletedTask, metrics, queues[id]);
            server.AddPlayer(session.Player);
        }

        using Barrier wave = new(count, _ => distributor.FlushPending());
        var workers = ids.Select(id => Task.Factory.StartNew(() =>
        {
            int round = 0;
            foreach (var packet in scripts[id])
            {
                if (packet is PacketPlayerLocationChanged && round++ % roundsPerWave == 0)
                    Assert.IsTrue(wave.SignalAndWait(TimeSpan.FromSeconds(10)), $"player {id}, round {round}");
                processor.HandlePacket(server.Players[id], default, packet);
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(30));
        distributor.FlushPending();

        foreach (int id in ids)
            Replay(id, server, queues[id].Reader, expected);
    }

    private static IEnumerable<IContextualPacket> BuildScript(int id, Func<int, int, PlayerLocation> location)
    {
        PlayerLocation previous = PlayerLocation.Empty;
        for (int round = 0; round < Rounds; round++)
        {
            var next = location(id, round);
            bool reset = next.IsInMap && (!previous.IsInMap || previous.Map != next.Map);
            int first = round * Frames;
            yield return new PacketPlayerLocationChanged(next, reset ? new PlayerState
            {
                Position = new(id, first), Animation = "idle", AnimationFrame = (ushort)first,
                Scale = Vector2.One, StateFlags = PlayerStateFlags.None, Dashes = 0, DeltaTime = 0,
                PlayerSpriteMode = default, HoldableInfo = default, FollowerInfos = [], WindDirection = default
            } : null);
            previous = next;
            if (!next.IsInMap)
                continue;

            for (int n = first + 1; n <= first + Frames; n++)
            {
                bool initial = n == first + 1;
                var flags = initial ? PlayerStateDelta.FrameFlags.HasFollowerInitials | PlayerStateDelta.FrameFlags.DashesChange
                    : PlayerStateDelta.FrameFlags.HasFollowerDeltas;
                PlayerStateDelta delta = new(new(id, n), "run", (ushort)n, Vector2.One, flags, PlayerStateFlags.None);
                if (initial)
                {
                    delta.Dashes = (byte)(round + 1);
                    delta.FollowerInitials = [new(FollowerType.Strawberry, $"berry{id}", "idle", (ushort)n, default)];
                }
                else
                    delta.FollowerDeltas = [new("moving", (ushort)n, default)];
                yield return new PacketPlayerFrame(delta);
            }
        }
    }

    private static void Replay(int viewer, ServerState server, ChannelReader<EnvelopedPacket> queue,
        Dictionary<int, PacketPlayerLocationChanged[]> expected)
    {
        int channel = ChannelInfo.MainChannelID;
        ClientState client = new(new PacketClientInitial(channel, viewer, server.Players[viewer].Info,
            [new(channel, new ChannelInfo("main"))], [], [], new("", ""), ""), showAvatar: false);
        foreach (var peer in server.Players.Values.Where(c => c.ID != viewer))
            client.OnNewPlayerJoined(channel, peer.ID, peer.Info, PlayerGlobalFlags.None);
        ClientPacketProcessor processor = new(new PlayerFrameBuffer(), new ClientRequestHandler());
        var entries = new Queue<PlayerLocation>(expected[viewer].Where(p => p.InitialState is not null || p.Location.IsInDebugMap)
            .Select(p => p.Location));
        int[] rounds = new int[expected.Count + 1];
        while (queue.TryRead(out var item))
        {
            if (item.Packet is PacketPlayerLocationChangedResponse snapshot)
            {
                // The response marks the receiver's map boundary in the outbound stream.
                client.OnPlayerLocationChanged(entries.Dequeue());
                var visible = client.Players.Values.Where(p => p.Location.IsInMap && p.Location.Map == client.Self.Location.Map);
                CollectionAssert.AreEquivalent(visible.Select(p => p.ID).ToArray(), snapshot.Players.Select(p => p.PlayerID).ToArray(), $"viewer {viewer}");
                foreach (var peer in client.Players.Values)
                    peer.State = null;
                processor.Dispatch(client, item);
                continue;
            }

            Assert.IsTrue(item.Envelope.HasSender);
            int id = item.Envelope.SenderPlayerID;
            var remote = client.GetPlayer(id);
            string context = $"viewer {viewer}, sender {id}, round {rounds[id]}";
            if (item.Packet is PacketPlayerLocationChangedNotification move)
            {
                if (remote.Location.IsInMap && remote.Location.Map == client.Self.Location.Map
                    && move.Location.IsInMap && move.Location.Map == remote.Location.Map && move.InitialState is null)
                {
                    Assert.IsNotNull(remote.State, context);
                    Assert.AreEqual(new Vector2(id, rounds[id] * Frames), remote.State.Position, context);
                }
                var planned = expected[id][rounds[id]++];
                Assert.AreEqual(planned.Location, move.Location, context);
                bool needsState = planned.InitialState is not null && move.Location.Map == client.Self.Location.Map;
                Assert.AreEqual(needsState, move.InitialState is not null, context);
                if (needsState)
                    Assert.AreEqual(new Vector2(id, (rounds[id] - 1) * Frames), move.InitialState!.Position, context);
                // A broadcast shares one packet, whereas deserialization gives each client its own state.
                processor.Dispatch(client, new(item.Envelope, new PacketPlayerLocationChangedNotification(move.Location, move.InitialState?.Clone())));
            }
            else
            {
                Assert.AreEqual(client.Self.Location.Map, remote.Location.Map, context);
                Assert.IsTrue(remote.Location.IsInMap, context);
                Assert.IsNotNull(remote.State, context);
                int previous = remote.State.AnimationFrame;
                processor.Dispatch(client, item);
                if (item.Packet is PacketPlayerFrame)
                    Assert.AreEqual(previous + 1, (int)remote.State.AnimationFrame, context);
                else
                    Assert.IsGreaterThan(previous, (int)remote.State.AnimationFrame, context);
                Assert.AreEqual(new Vector2(id, remote.State.AnimationFrame), remote.State.Position, context);
                Assert.AreEqual((byte)rounds[id], remote.State.Dashes, context);
                Assert.AreEqual(remote.State.AnimationFrame, remote.State.FollowerInfos.Single().AnimationFrame, context);
            }
        }

        Assert.IsEmpty(entries, $"viewer {viewer}");
        foreach (var peer in client.Players.Values)
        {
            int id = peer.ID;
            string context = $"viewer {viewer}, sender {id}";
            var final = expected[id][^1].Location;
            Assert.AreEqual(Rounds, rounds[id], context);
            Assert.AreEqual(final, peer.Location, context);
            if (!final.IsInMap || final.Map != expected[viewer][^1].Location.Map)
            {
                Assert.IsNull(peer.State, context);
                continue;
            }
            Assert.IsNotNull(peer.State, context);
            Assert.AreEqual(new Vector2(id, Rounds * Frames), peer.State.Position, context);
            Assert.AreEqual((byte)Rounds, peer.State.Dashes, context);
            var follower = peer.State.FollowerInfos.Single();
            Assert.AreEqual($"berry{id}", follower.SpriteID.Value, context);
            Assert.AreEqual((ushort)(Rounds * Frames), follower.AnimationFrame, context);
        }
    }

    private sealed class TestConnection : INetworkConnection
    {
        public string RemoteAddress => "test";
        public Stream Stream => Stream.Null;
        public void Shutdown() { }
        public void Dispose() { }
    }
}
