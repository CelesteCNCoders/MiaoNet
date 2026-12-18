using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerPlayerGlobalFlagPacketHandlerTests
{
    [TestMethod]
    public void GlobalFlagsUpdateAndBroadcastToOtherPlayersInTheSameChannelAcrossMaps()
    {
        using ServerState state = new();
        ServerChannel channel = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel otherChannel = state.CreateNewChannel(new ChannelInfo("other"));
        state.AddChannel(otherChannel);
        ServerPlayer sender = ServerTestSession.CreatePlayer(channel, 1, out _);
        ServerPlayer sameChannelOtherMap = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> sameChannelQueue);
        ServerPlayer other = ServerTestSession.CreatePlayer(otherChannel, 3, out Channel<EnvelopedPacket> otherChannelQueue);
        sender.GlobalFlags = PlayerGlobalFlags.Interactions;
        state.AddPlayer(sender);
        state.AddPlayer(sameChannelOtherMap);
        state.AddPlayer(other);
        ServerPacketHandlerRegister register = new();
        new ServerPlayerGlobalFlagPacketHandler(new(), state).Register(register);
        ServerPacketDispatcher dispatcher = new(register);
        PacketUpdateGlobalFlag packet = new(PlayerGlobalFlags.Paused);

        dispatcher.DispatchPacket(sender, default, packet);

        Assert.AreEqual(PlayerGlobalFlags.Paused, sender.GlobalFlags);
        Assert.IsTrue(sameChannelQueue.Reader.TryRead(out EnvelopedPacket forwarded));
        Assert.AreSame(packet, forwarded.Packet);
        Assert.IsTrue(forwarded.Envelope.HasSender);
        Assert.AreEqual(sender.ID, forwarded.Envelope.SenderPlayerID);
        Assert.IsFalse(otherChannelQueue.Reader.TryRead(out _));
        state.RemovePlayer(sender);
        state.RemovePlayer(sameChannelOtherMap);
        state.RemovePlayer(other);
    }

    [TestMethod]
    public void GlobalFlagsCanBeCleared()
    {
        using ServerState state = new();
        ServerPlayer sender = ServerTestSession.CreatePlayer(state.Channels[ChannelInfo.MainChannelID], 1, out _);
        sender.GlobalFlags = PlayerGlobalFlags.Paused;
        ServerPacketHandlerRegister register = new();
        new ServerPlayerGlobalFlagPacketHandler(new(), state).Register(register);
        ServerPacketDispatcher dispatcher = new(register);

        dispatcher.DispatchPacket(sender, default, new PacketUpdateGlobalFlag(PlayerGlobalFlags.None));

        Assert.AreEqual(PlayerGlobalFlags.None, sender.GlobalFlags);
    }

    [TestMethod]
    public async Task GlobalFlagMutationWaitsForMembershipWriteTransaction()
    {
        using ServerState state = new();
        ServerPlayer sender = ServerTestSession.CreatePlayer(state.Channels[ChannelInfo.MainChannelID], 1, out _);
        ServerPacketHandlerRegister register = new();
        new ServerPlayerGlobalFlagPacketHandler(new(), state).Register(register);
        ServerPacketDispatcher dispatcher = new(register);

        state.StateLock.EnterWriteLock();
        Task handling = Task.Run(() => dispatcher.DispatchPacket(
            sender,
            default,
            new PacketUpdateGlobalFlag(PlayerGlobalFlags.Paused)
        ));
        try
        {
            Assert.IsTrue(SpinWait.SpinUntil(() => state.StateLock.WaitingWriteCount > 0, TimeSpan.FromSeconds(2)));
            Assert.IsFalse(handling.IsCompleted);
            Assert.AreEqual(PlayerGlobalFlags.None, sender.GlobalFlags);
        }
        finally
        {
            state.StateLock.ExitWriteLock();
        }

        await handling;
        Assert.AreEqual(PlayerGlobalFlags.Paused, sender.GlobalFlags);
    }
}
