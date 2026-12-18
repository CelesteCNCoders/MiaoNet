using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerFramePacketHandlerTests
{
    [TestMethod]
    public void FrameUpdatesStateAndForwardsOnlyWithinTheSameMap()
    {
        ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        PlayerLocation location = new("map", AreaMode.Normal, "room");
        ServerPlayer sender = CreatePlayer(channel, 1, location, CreatePlayerState(), out _);
        ServerPlayer sameMap = CreatePlayer(channel, 2, new("map", AreaMode.Normal, "other-room"), CreatePlayerState(), out Channel<EnvelopedPacket> sameMapQueue);
        ServerPlayer otherMap = CreatePlayer(channel, 3, new("another-map", AreaMode.Normal, "room"), CreatePlayerState(), out Channel<EnvelopedPacket> otherMapQueue);
        ServerPacketDispatcher dispatcher = CreateDispatcher();
        PlayerStateDelta delta = CreateDelta(new(10, 20));
        PacketPlayerFrame packet = new(delta);

        dispatcher.DispatchPacket(sender, default, packet);

        Assert.AreEqual(delta.Position, sender.State!.Position);
        Assert.IsTrue(sameMapQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreSame(packet, forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasSender);
        Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
        Assert.IsFalse(otherMapQueue.Reader.TryRead(out _));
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

    private static ServerPacketDispatcher CreateDispatcher()
    {
        ServerPacketHandlerRegister register = new();
        new ServerPlayerFramePacketHandler(NullLogger<ServerPlayerFramePacketHandler>.Instance, new(new()), ServerTestOptions.KickReasons).Register(register);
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
