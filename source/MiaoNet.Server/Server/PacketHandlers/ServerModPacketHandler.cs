using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerModPacketHandler : IServerPacketHandler
{
    private readonly ServerState state;
    private readonly ServerPacketBroadcaster broadcaster;
    private readonly ILogger<ServerModPacketHandler> logger;

    public ServerModPacketHandler(ServerState state, ServerPacketBroadcaster broadcaster, ILogger<ServerModPacketHandler> logger)
    {
        this.state = state;
        this.broadcaster = broadcaster;
        this.logger = logger;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketModSend>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketModSend packet)
    {
        if (!player.ProtocolIDs.Contains(packet.ProtocolID))
        {
            logger.LogInformation(
                AppEvents.NetMod,
                "Disconnecting {player} for sending undeclared NetMod protocol {protocolID}.",
                player,
                packet.ProtocolID
            );
            player.Endpoint.Disconnect(DisconnectReason.InvalidPacketWithState);
            return;
        }
        if (!player.TryConsumeModTraffic(packet.Payload.Length))
        {
            logger.LogInformation(
                AppEvents.NetMod,
                "Disconnecting {player} for exceeding the NetMod traffic limit.",
                player
            );
            player.Endpoint.Disconnect(DisconnectReason.Kicked, "Too much NetMod traffic.");
            return;
        }

        using var scopeLock = state.StateLock.AcquireReadLock();
        IEnumerable<ServerPlayer> recipients = packet.Audience.Scope switch
        {
            AudienceScope.Global => state.Players.Values,
            AudienceScope.Channel => player.Channel.Players,
            AudienceScope.Map => player.Channel.GetMap(player.Location.Map)?.Players ?? [],
            AudienceScope.Player or AudienceScope.Players => ResolveTargets(packet.Audience.Targets),
            _ => throw new ArgumentOutOfRangeException(nameof(packet))
        };
        broadcaster.Queue(
            new PacketModDelivery(packet.ProtocolID, packet.Payload),
            recipients,
            PacketEnvelope.FromSender(player.ID),
            target => target != player && target.ProtocolIDs.Contains(packet.ProtocolID)
        );
    }

    private IEnumerable<ServerPlayer> ResolveTargets(IReadOnlyList<int> targets)
    {
        foreach (int id in targets.Distinct())
        {
            if (state.Players.TryGetValue(id, out var target))
                yield return target;
        }
    }
}
