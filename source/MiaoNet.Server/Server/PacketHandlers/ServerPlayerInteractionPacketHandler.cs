using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerPlayerInteractionPacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerPlayerInteractionPacketHandler> logger;
    private readonly ServerState serverState;

    public ServerPlayerInteractionPacketHandler(ILogger<ServerPlayerInteractionPacketHandler> logger, ServerState serverState)
    {
        this.logger = logger;
        this.serverState = serverState;
    }

    public void Register(ServerPacketHandlerRegister register)
    {
        register.Register<PacketPlayerGrabPlayer>(HandlePacket);
        register.Register<PacketPlayerGrabJumpOut>(HandlePacket);
    }

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerGrabPlayer packet)
    {
        using var scopeLock = serverState.StateLock.AcquireReadLock();
        if (!serverState.Players.TryGetValue(packet.PlayerID, out var target))
            return;
        if (!target.ShouldSyncFrom(player))
            return;

        if (!packet.IsRelease && !PlayerInteractionValidator.CanGrab(player, target))
        {
            logger.LogWarning(
                AppEvents.GameState,
                "Player {source} tried to grab {target} outside an enabled sync scope.",
                player.Info,
                target.Info
            );
            return;
        }

        if (packet.IsRelease && !PlayerInteractionValidator.IsValidReleaseForce(packet.Force))
        {
            logger.LogWarning(AppEvents.GameState, "Player {source} sent an invalid release force.", player.Info);
            return;
        }

        PacketPlayerGrabPlayer forwarded = packet.IsRelease
            ? new(player.ID, packet.Force)
            : new(player.ID);
        target.Endpoint.TryQueuePacket(default, forwarded);
    }

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerGrabJumpOut packet)
    {
        using var scopeLock = serverState.StateLock.AcquireReadLock();
        if (!serverState.Players.TryGetValue(packet.PlayerID, out var target))
            return;
        if (target.Channel != player.Channel
            || target.Location.Map != player.Location.Map)
            return;

        target.Endpoint.TryQueuePacket(default, new PacketPlayerGrabJumpOut(player.ID));
    }
}
