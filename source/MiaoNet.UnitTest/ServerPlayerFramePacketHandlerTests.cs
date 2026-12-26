using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using FrameFlags = MiaoNet.Shared.PlayerStateDelta.FrameFlags;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerFramePacketHandlerTests
{
    [TestMethod]
    public void FrameUpdatesStateAndImmediatelyForwardsOnlyWithinTheSameRoom()
    {
        ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, location, CreatePlayerState(), out _);
        CreatePlayer(channel, 2, location, CreatePlayerState(), out var sameMapQueue);
        CreatePlayer(channel, 4, new("map", AreaMode.Normal, "other-room"), CreatePlayerState(), out var distantQueue);
        ServerPlayer otherMap = CreatePlayer(channel, 3, new("another-map", AreaMode.Normal, "room"), CreatePlayerState(), out Channel<EnvelopedPacket> otherMapQueue);
        ServerFrameDistributor distributor = new(state);
        ServerPacketDispatcher dispatcher = CreateDispatcher(distributor);
        distributor.FlushPending();
        PlayerStateDelta delta = CreateDelta(new(10, 20));
        PacketPlayerFrame packet = new(delta);

        dispatcher.DispatchPacket(sender, default, packet);

        Assert.AreEqual(delta.Position, sender.State!.Position);
        Assert.IsTrue(sameMapQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreSame(packet, forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasSender);
        Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
        Assert.IsFalse(distantQueue.Reader.TryRead(out _));
        Assert.IsFalse(otherMapQueue.Reader.TryRead(out _));
    }

    [TestMethod]
    public void DistantSamplePreservesChangesAndFreezesTheFollowerListAtEmission()
    {
        using ServerState state = new();
        ServerFrameDistributor distributor = new(state);
        var dispatcher = CreateDispatcher(distributor);
        var channel = state.MainChannel;
        var sender = CreatePlayer(channel, 1, new("map", AreaMode.Normal, "a"), CreatePlayerState(), out _);
        CreatePlayer(channel, 2, new("map", AreaMode.Normal, "b"), CreatePlayerState(), out var queue);
        distributor.FlushPending();
        var first = new PlayerStateDelta(Vector2.Zero, "idle", 0, Vector2.One,
            FrameFlags.HasFollowerInitials | FrameFlags.HasWindDirection | FrameFlags.DashesChange | FrameFlags.HasHoldable, default)
        {
            FollowerInitials = [new(FollowerType.Key, "key", "idle", 0, default)],
            WindDirection = new(7, 8), Dashes = 2, HoldableInfo = new(HoldableType.Theo, new Vector2(4, 5))
        };
        var second = new PlayerStateDelta(new(10, 12), "run", 1, Vector2.One,
            FrameFlags.HasFollowerDeltas | FrameFlags.HasHoldable, default)
        {
            FollowerDeltas = [new("move", 1, new(2, 3))], HoldableInfo = new(HoldableType.Theo, null)
        };
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(first));
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(second));
        Assert.IsFalse(queue.Reader.TryRead(out _));
        distributor.FlushPending();
        distributor.FlushPending();
        var next = new PlayerStateDelta(new(20, 12), "run", 2, Vector2.One, FrameFlags.HasFollowerDeltas, default)
        {
            FollowerDeltas = [new("move", 2, new(5, 6))]
        };
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(next));

        Assert.IsTrue(queue.Reader.TryRead(out var frame));
        Assert.IsFalse(queue.Reader.TryRead(out _));
        Assert.AreEqual(sender.ID, frame.Envelope.SenderPlayerID);
        var sample = (PacketSampledPlayerFrame)frame.Packet;
        Assert.AreEqual((ushort)100, sample.PlaybackMilliseconds);
        var remote = CreatePlayerState();
        remote.ApplyDelta(sample.StateDelta);
        Assert.AreEqual(second.Position, remote.Position);
        Assert.AreEqual(first.Dashes, remote.Dashes);
        Assert.AreEqual(first.WindDirection, remote.WindDirection);
        Assert.AreEqual(first.HoldableInfo.Offset, remote.HoldableInfo.Offset);
        Assert.AreEqual("key", remote.FollowerInfos.Single().SpriteID.Value);
        Assert.AreEqual((ushort)1, remote.FollowerInfos.Single().AnimationFrame);
        distributor.FlushPending();
        Assert.IsTrue(queue.Reader.TryRead(out frame));
        remote.ApplyDelta(((PacketSampledPlayerFrame)frame.Packet).StateDelta);
        Assert.AreEqual((ushort)2, remote.FollowerInfos.Single().AnimationFrame);
        Assert.AreEqual(HoldableType.None, remote.HoldableInfo.Type);
    }

    [TestMethod]
    public void RoomChangeCatchesUpOnlyTheMovingViewerAndDoesNotRepeatItsSnapshot()
    {
        using ServerState state = new();
        ServerFrameDistributor distributor = new(state);
        var dispatcher = CreateDispatcher(distributor);
        var channel = state.MainChannel;
        PlayerLocation room = new("map", AreaMode.Normal, "a");
        PlayerLocation other = new("map", AreaMode.Normal, "b");
        var sender = CreatePlayer(channel, 1, room, CreatePlayerState(), out _);
        var viewer = CreatePlayer(channel, 2, other, CreatePlayerState(), out var queue);
        CreatePlayer(channel, 3, other, CreatePlayerState(), out var distant);
        distributor.FlushPending();
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(CreateDelta(new(1, 0))));
        dispatcher.DispatchPacket(viewer, default, new PacketPlayerLocationChanged(room, null));
        Assert.IsTrue(queue.Reader.TryRead(out var frame));
        var catchUp = (PacketSampledPlayerFrame)frame.Packet;
        Assert.AreEqual((ushort)0, catchUp.PlaybackMilliseconds);
        Assert.AreEqual(new Vector2(1, 0), catchUp.StateDelta.Position);
        dispatcher.DispatchPacket(viewer, default, new PacketPlayerLocationChanged(other, null));
        CreatePlayer(channel, 4, other, CreatePlayerState(), out var late);
        var second = new PacketPlayerFrame(CreateDelta(new(2, 0)));
        dispatcher.DispatchPacket(sender, default, second);
        distributor.FlushPending();
        foreach (var recipient in new[] { queue, late })
        {
            Assert.IsTrue(recipient.Reader.TryRead(out var item));
            Assert.AreSame(second, item.Packet);
            Assert.IsFalse(recipient.Reader.TryRead(out _));
        }
        Assert.IsTrue(distant.Reader.TryRead(out var enter));
        Assert.IsInstanceOfType<PacketPlayerLocationChangedNotification>(enter.Packet);
        Assert.IsTrue(distant.Reader.TryRead(out var leave));
        Assert.IsInstanceOfType<PacketPlayerLocationChangedNotification>(leave.Packet);
        Assert.IsTrue(distant.Reader.TryRead(out var merged));
        Assert.AreEqual(second.StateDelta.Position, ((PacketSampledPlayerFrame)merged.Packet).StateDelta.Position);
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(CreateDelta(new(3, 0))));
        Assert.IsFalse(queue.Reader.TryRead(out _));
        distributor.FlushPending();
        Assert.IsTrue(queue.Reader.TryRead(out frame));
        Assert.IsInstanceOfType<PacketSampledPlayerFrame>(frame.Packet);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MapEntryAndRoomChangeFinishTheCurrentWindowAtFullRateInBothDirections(bool joining)
    {
        using ServerState state = new();
        ServerFrameDistributor distributor = new(state);
        var dispatcher = CreateDispatcher(distributor);
        PlayerLocation room = new("map", AreaMode.Normal, "a");
        PlayerLocation other = new("map", AreaMode.Normal, "b");
        var first = CreatePlayer(state.MainChannel, 1, room, CreatePlayerState(), out var firstQueue);
        if (joining)
            distributor.FlushPending();
        var second = CreatePlayer(state.MainChannel, 2, joining ? other : room, CreatePlayerState(), out var secondQueue);
        if (!joining)
        {
            distributor.FlushPending();
            dispatcher.DispatchPacket(first, default, new PacketPlayerLocationChanged(other, null));
            Assert.IsTrue(secondQueue.Reader.TryRead(out var move));
            Assert.IsInstanceOfType<PacketPlayerLocationChangedNotification>(move.Packet);
        }
        var frame = new PacketPlayerFrame(CreateDelta(new(1, 0)));
        dispatcher.DispatchPacket(first, default, frame);
        dispatcher.DispatchPacket(second, default, frame);
        distributor.FlushPending();
        foreach (var queue in new[] { firstQueue, secondQueue })
        {
            Assert.IsTrue(queue.Reader.TryRead(out var original));
            Assert.AreSame(frame, original.Packet);
            Assert.IsFalse(queue.Reader.TryRead(out _));
        }
        dispatcher.DispatchPacket(first, default, frame);
        dispatcher.DispatchPacket(second, default, frame);
        Assert.IsFalse(firstQueue.Reader.TryRead(out _));
        Assert.IsFalse(secondQueue.Reader.TryRead(out _));
        distributor.FlushPending();
        Assert.IsTrue(firstQueue.Reader.TryRead(out var sampled));
        Assert.IsInstanceOfType<PacketSampledPlayerFrame>(sampled.Packet);
        Assert.IsTrue(secondQueue.Reader.TryRead(out sampled));
        Assert.IsInstanceOfType<PacketSampledPlayerFrame>(sampled.Packet);
    }

    [TestMethod]
    public void LowSourceRateForwardsOriginalFramesWithoutOvertakingPendingChanges()
    {
        using ServerState state = new();
        ServerFrameDistributor distributor = new(state);
        var dispatcher = CreateDispatcher(distributor);
        var sender = CreatePlayer(state.MainChannel, 1, new("map", AreaMode.Normal, "a"), CreatePlayerState(), out _);
        CreatePlayer(state.MainChannel, 2, new("map", AreaMode.Normal, ""), null, out var queue);
        distributor.FlushPending();
        dispatcher.DispatchPacket(sender, default, new PacketPlayerFrame(CreateDelta(new(1, 0))));
        state.TickRate = 5;
        var current = new PacketPlayerFrame(CreateDelta(new(2, 0)));
        dispatcher.DispatchPacket(sender, default, current);
        Assert.IsTrue(queue.Reader.TryRead(out var first));
        Assert.AreEqual(new Vector2(1, 0), ((PacketSampledPlayerFrame)first.Packet).StateDelta.Position);
        Assert.IsTrue(queue.Reader.TryRead(out var second));
        Assert.AreSame(current, second.Packet);
        distributor.FlushPending();
        Assert.IsFalse(queue.Reader.TryRead(out _));
    }

    [TestMethod]
    public async Task ChangingCrossRoomTickRateReschedulesPendingFramesAndCanDisableSampling()
    {
        using ServerState state = new(crossRoomTickRate: 1);
        ServerAdministration admin = new(state, new(), NullLogger<ServerAdministration>.Instance);
        ServerFrameDistributor distributor = new(state);
        var dispatcher = CreateDispatcher(distributor);
        var sender = CreatePlayer(state.MainChannel, 1, new("map", AreaMode.Normal, "a"), CreatePlayerState(), out _);
        CreatePlayer(state.MainChannel, 2, new("map", AreaMode.Normal, "b"), CreatePlayerState(), out var queue);
        distributor.FlushPending();
        FakeTimeProvider time = new();
        using ServerFrameSampler sampler = new(state, distributor, time);
        await sampler.StartAsync(CancellationToken.None);
        try
        {
            var frame = new PacketPlayerFrame(CreateDelta(new(1, 2)));
            dispatcher.DispatchPacket(sender, default, frame);
            Assert.IsTrue(admin.TrySetCrossRoomTickRate(15));
            time.Advance(TimeSpan.FromMilliseconds(66));
            Assert.IsFalse(queue.Reader.TryRead(out _));
            Assert.IsTrue(admin.TrySetCrossRoomTickRate(15));
            time.Advance(TimeSpan.FromMilliseconds(1));
            var item = await queue.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            var sample = (PacketSampledPlayerFrame)item.Packet;
            Assert.AreEqual((ushort)67, sample.PlaybackMilliseconds);
            Assert.AreEqual(frame.StateDelta.Position, sample.StateDelta.Position);

            Assert.IsTrue(admin.TrySetCrossRoomTickRate(60));
            dispatcher.DispatchPacket(sender, default, frame);
            Assert.IsTrue(queue.Reader.TryRead(out var original));
            Assert.AreSame(frame, original.Packet);
        }
        finally
        {
            await sampler.StopAsync(CancellationToken.None);
        }
    }

    [TestMethod]
    public async Task SamplerDeliversLastFrameWithoutWaitingForMoreInput()
    {
        using ServerState state = new();
        ServerFrameDistributor distributor = new(state);
        var sender = CreatePlayer(state.MainChannel, 1, new("map", AreaMode.Normal, "a"), CreatePlayerState(), out _);
        CreatePlayer(state.MainChannel, 2, new("map", AreaMode.Normal, "b"), CreatePlayerState(), out var queue);
        distributor.FlushPending();
        var last = CreateDelta(new(17, 23));
        CreateDispatcher(distributor).DispatchPacket(sender, default, new PacketPlayerFrame(last));
        using ServerFrameSampler sampler = new(state, distributor);
        await sampler.StartAsync(CancellationToken.None);
        try
        {
            var item = await queue.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            Assert.AreEqual(last.Position, ((PacketSampledPlayerFrame)item.Packet).StateDelta.Position);
        }
        finally
        {
            await sampler.StopAsync(CancellationToken.None);
        }
    }

    [TestMethod]
    public void FrameWithoutInitialStateDisconnectsWithoutBroadcasting()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, location, null, out _);
        ServerPlayer recipient = CreatePlayer(channel, 2, location, CreatePlayerState(), out Channel<EnvelopedPacket> recipientQueue);

        CreateDispatcher().DispatchPacket(sender, default, new PacketPlayerFrame(CreateDelta(default)));

        Assert.IsFalse(sender.Endpoint.TryQueuePacket(new PacketPing()));
        Assert.IsFalse(recipientQueue.Reader.TryRead(out _));
    }

    [TestMethod]
    public async Task FrameWaitsForMapSnapshotWriteLockBeforeUpdatingAndBroadcasting()
    {
        ServerChannel channel = new(0, new ChannelInfo("main"));
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, location, CreatePlayerState(), out _);
        ServerPlayer recipient = CreatePlayer(channel, 2, location, CreatePlayerState(), out Channel<EnvelopedPacket> recipientQueue);
        ReaderWriterLockSlim mapLock = channel.Maps[location.Map].StateLock;
        PlayerStateDelta delta = CreateDelta(new(10, 20));
        using ManualResetEventSlim locked = new();
        using ManualResetEventSlim release = new();
        Thread lockThread = new(() =>
        {
            mapLock.EnterWriteLock();
            try
            {
                locked.Set();
                release.Wait();
            }
            finally
            {
                mapLock.ExitWriteLock();
            }
        });
        lockThread.Start();
        locked.Wait(TimeSpan.FromSeconds(2));
        Task dispatch = Task.Run(() => CreateDispatcher().DispatchPacket(sender, default, new PacketPlayerFrame(delta)));
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => mapLock.WaitingReadCount > 0, TimeSpan.FromSeconds(2)));
            Assert.IsFalse(dispatch.IsCompleted);
            Assert.AreEqual(Vector2.Zero, sender.State!.Position);
            Assert.IsFalse(recipientQueue.Reader.TryRead(out _));
        }
        finally
        {
            release.Set();
            Assert.IsTrue(lockThread.Join(TimeSpan.FromSeconds(2)));
        }

        await dispatch;
        Assert.AreEqual(delta.Position, sender.State!.Position);
        Assert.IsTrue(recipientQueue.Reader.TryRead(out _));
    }

    [TestMethod]
    public async Task FrameWaitsOnlyForItsOwnMapWriteLock()
    {
        ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        PlayerLocation firstLocation = new("map-a", AreaMode.Normal, "room");
        PlayerLocation secondLocation = new("map-b", AreaMode.Normal, "room");
        ServerPlayer first = CreatePlayer(channel, 1, firstLocation, CreatePlayerState(), out Channel<EnvelopedPacket> firstQueue);
        ServerPlayer firstRecipient = CreatePlayer(channel, 3, firstLocation, CreatePlayerState(), out Channel<EnvelopedPacket> firstRecipientQueue);
        ServerPlayer second = CreatePlayer(channel, 2, secondLocation, CreatePlayerState(), out Channel<EnvelopedPacket> secondQueue);
        ServerPlayer secondRecipient = CreatePlayer(channel, 4, secondLocation, CreatePlayerState(), out Channel<EnvelopedPacket> secondRecipientQueue);
        ReaderWriterLockSlim secondMapLock = channel.Maps[secondLocation.Map].StateLock;
        ServerPacketDispatcher dispatcher = CreateDispatcher();
        using ManualResetEventSlim locked = new();
        using ManualResetEventSlim release = new();
        Thread lockThread = new(() =>
        {
            secondMapLock.EnterWriteLock();
            try
            {
                locked.Set();
                release.Wait();
            }
            finally
            {
                secondMapLock.ExitWriteLock();
            }
        });
        lockThread.Start();
        Assert.IsTrue(locked.Wait(TimeSpan.FromSeconds(2)));
        try
        {
            Task firstDispatch = Task.Run(() => dispatcher.DispatchPacket(
                first, default, new PacketPlayerFrame(CreateDelta(new(10, 20)))
            ));
            await firstDispatch.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.IsTrue(firstRecipientQueue.Reader.TryRead(out _));

            Task secondDispatch = Task.Run(() => dispatcher.DispatchPacket(
                second, default, new PacketPlayerFrame(CreateDelta(new(30, 40)))
            ));
            Assert.IsTrue(SpinWait.SpinUntil(() => secondMapLock.WaitingReadCount > 0, TimeSpan.FromSeconds(2)));
            Assert.IsFalse(secondDispatch.IsCompleted);
            release.Set();
            Assert.IsTrue(lockThread.Join(TimeSpan.FromSeconds(2)));

            await secondDispatch.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.IsTrue(secondRecipientQueue.Reader.TryRead(out _));
        }
        finally
        {
            release.Set();
            Assert.IsTrue(lockThread.Join(TimeSpan.FromSeconds(2)));
        }
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerFrameDistributor? distributor = null)
    {
        ServerPacketHandlerRegister register = new();
        new ServerPlayerFramePacketHandler(NullLogger<ServerPlayerFramePacketHandler>.Instance, distributor ?? new(new())).Register(register);
        new ServerPlayerLocationPacketHandler(NullLogger<ServerPlayerLocationPacketHandler>.Instance, new(), new()).Register(register);
        return new(register);
    }

    private static ServerPlayer CreatePlayer(
        ServerChannel channel,
        int id,
        PlayerLocation location,
        PlayerState? state,
        out Channel<EnvelopedPacket> queue
    )
    {
        ServerPlayer player = ServerTestSession.CreatePlayer(channel, id, out queue);
        player.Location = location;
        player.State = state;
        using (new ServerMapWriteLockScope(channel.GetMap(location.Map)))
        {
            channel.OnAddPlayer(player);
        }
        return player;
    }

    private static PlayerState CreatePlayerState()
        => new()
        {
            Position = Vector2.Zero,
            Animation = string.Empty,
            AnimationFrame = 0,
            Scale = Vector2.One,
            StateFlags = PlayerStateFlags.None,
            Dashes = 0,
            DeltaTime = 0,
            PlayerSpriteMode = default,
            HoldableInfo = default,
            FollowerInfos = [],
            WindDirection = Vector2.Zero
        };

    private static PlayerStateDelta CreateDelta(Vector2 position)
        => new(position, "run", 1, Vector2.One, PlayerStateDelta.FrameFlags.None, PlayerStateFlags.None);
}
