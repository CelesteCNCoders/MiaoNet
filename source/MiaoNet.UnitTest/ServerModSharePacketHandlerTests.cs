using System.Threading.Channels;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerModSharePacketHandlerTests
{
    [TestMethod]
    public async Task ChangedTargetMapDuringLookupReturnsMapChanged()
    {
        using ServerState state = new();
        ServerChannel channel = state.MainChannel;
        PlayerMapLocation requestedMap = new("Collab/Map", AreaMode.Normal);
        PlayerMapLocation changedMap = new("Other/Map", AreaMode.Normal);
        ServerPlayer requester = ServerTestSession.CreatePlayer(channel, 1, out Channel<EnvelopedPacket> requesterQueue);
        ServerSession targetSession = ServerTestSession.Create(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        ServerPlayer target = targetSession.Player;
        target.Location = new PlayerLocation(requestedMap, "room");
        state.AddPlayer(requester);
        state.AddPlayer(target);
        ServerPacketDispatcher dispatcher = CreateDispatcher(state);

        dispatcher.DispatchPacket(requester, PacketEnvelope.FromRequest(14), new PacketModShareRequest(target.ID, requestedMap, LanguageCode.English));
        Assert.IsTrue(targetQueue.Reader.TryRead(out EnvelopedPacket modInfoRequest));
        Assert.IsInstanceOfType<PacketModInfoRequest>(modInfoRequest.Packet);
        Assert.AreEqual(LanguageCode.English, Assert.IsInstanceOfType<PacketModInfoRequest>(modInfoRequest.Packet).Language);

        using (state.StateLock.AcquireWriteLock())
            target.Location = new PlayerLocation(changedMap, "room");
        await targetSession.HandlePacketAsync(
            PacketEnvelope.ReplyTo(modInfoRequest.Envelope.RequestID),
            new PacketModInfoResponse(PacketModInfoResponse.Result.Success, "MapMod", "Map Mod", new Version(1, 0, 0))
        );

        Assert.IsTrue(requesterQueue.Reader.TryRead(out EnvelopedPacket response));
        Assert.AreEqual(PacketModShareResponse.Result.MapChanged,
            Assert.IsInstanceOfType<PacketModShareResponse>(response.Packet).Status);

        using (state.StateLock.AcquireWriteLock())
            target.Location = new PlayerLocation(requestedMap, "room");
        state.RemovePlayer(requester);
        state.RemovePlayer(target);
    }

    [TestMethod]
    public void PlayerAlreadyOnDifferentMapIsNotQueried()
    {
        using ServerState state = new();
        ServerChannel channel = state.MainChannel;
        PlayerMapLocation currentMap = new("Current/Map", AreaMode.Normal);
        PlayerMapLocation requestedMap = new("Requested/Map", AreaMode.Normal);
        ServerPlayer requester = ServerTestSession.CreatePlayer(channel, 1, out Channel<EnvelopedPacket> requesterQueue);
        ServerPlayer target = ServerTestSession.CreatePlayer(channel, 2, out Channel<EnvelopedPacket> targetQueue);
        target.Location = new PlayerLocation(currentMap, "room");
        state.AddPlayer(requester);
        state.AddPlayer(target);

        CreateDispatcher(state).DispatchPacket(
            requester,
            PacketEnvelope.FromRequest(15),
            new PacketModShareRequest(target.ID, requestedMap, LanguageCode.SChinese)
        );

        Assert.IsTrue(requesterQueue.Reader.TryRead(out EnvelopedPacket response));
        Assert.AreEqual(PacketModShareResponse.Result.MapChanged,
            Assert.IsInstanceOfType<PacketModShareResponse>(response.Packet).Status);
        Assert.IsFalse(targetQueue.Reader.TryRead(out _));

        state.RemovePlayer(requester);
        state.RemovePlayer(target);
    }

    private static ServerPacketDispatcher CreateDispatcher(ServerState state)
    {
        ServerPacketHandlerRegister register = new();
        new ServerModSharePacketHandler(
            NullLogger<ServerModSharePacketHandler>.Instance,
            state,
            TimeSpan.FromSeconds(1)
        ).Register(register);
        return new(register);
    }
}
