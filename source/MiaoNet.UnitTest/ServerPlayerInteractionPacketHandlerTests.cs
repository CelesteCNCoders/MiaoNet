using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerInteractionPacketHandlerTests
{
    [TestMethod]
    public void GrabRequiresInteractionFlagsAndForwardsSourceId()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer source = ServerTestSession.CreatePlayer(channel, 1, out _);
        ServerPlayer target = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        source.Location = target.Location = new("map", AreaMode.Normal, "room");
        source.GlobalFlags = PlayerGlobalFlags.Interactions;
        target.GlobalFlags = PlayerGlobalFlags.Interactions;
        state.AddPlayer(source);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabPlayer(target.ID));

        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreEqual(source.ID, Assert.IsInstanceOfType<PacketPlayerGrabPlayer>(forwarded.Packet).PlayerID);
        Assert.IsFalse(forwarded.Envelope.HasSender);
        target.GlobalFlags = PlayerGlobalFlags.None;
        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabPlayer(target.ID));
        Assert.IsFalse(targetQueue.Reader.TryRead(out _));

        state.RemovePlayer(source);
        state.RemovePlayer(target);
    }

    [TestMethod]
    public void ReleaseRequiresFiniteForceButNotInteractionFlags()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer source = ServerTestSession.CreatePlayer(channel, 1, out _);
        ServerPlayer target = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        source.Location = target.Location = new("map", AreaMode.Normal, "room");
        state.AddPlayer(source);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabPlayer(target.ID, new Vector2(1, 2)));
        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        PacketPlayerGrabPlayer release = Assert.IsInstanceOfType<PacketPlayerGrabPlayer>(forwarded.Packet);
        Assert.IsTrue(release.IsRelease);
        Assert.AreEqual(new Vector2(1, 2), release.Force);

        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabPlayer(target.ID, new Vector2(float.NaN, 0)));
        Assert.IsFalse(targetQueue.Reader.TryRead(out _));

        state.RemovePlayer(source);
        state.RemovePlayer(target);
    }

    [TestMethod]
    public void JumpOutUsesSameChannelAndMapAndIgnoresMissingTarget()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerPlayer source = ServerTestSession.CreatePlayer(channel, 1, out _);
        ServerPlayer sameMap = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        ServerPlayer otherMap = ServerTestSession.CreatePlayer(channel, 3, out Channel<EnvelopedPacket> otherMapQueue);
        source.Location = sameMap.Location = new("map", AreaMode.Normal, "room");
        otherMap.Location = new("other-map", AreaMode.Normal, "room");
        state.AddPlayer(source);
        state.AddPlayer(sameMap);
        state.AddPlayer(otherMap);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabJumpOut(sameMap.ID));
        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreEqual(source.ID, Assert.IsInstanceOfType<PacketPlayerGrabJumpOut>(forwarded.Packet).PlayerID);
        Assert.IsFalse(otherMapQueue.Reader.TryRead(out _));
        dispatcher.DispatchPacket(source, default, new PacketPlayerGrabJumpOut(int.MaxValue));
        Assert.IsFalse(otherMapQueue.Reader.TryRead(out _));

        state.RemovePlayer(source);
        state.RemovePlayer(sameMap);
        state.RemovePlayer(otherMap);
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerState state)
    {
        ServerPacketHandlerRegister register = new();
        new ServerPlayerInteractionPacketHandler(NullLogger<ServerPlayerInteractionPacketHandler>.Instance, state).Register(register);
        return new(register);
    }
}
