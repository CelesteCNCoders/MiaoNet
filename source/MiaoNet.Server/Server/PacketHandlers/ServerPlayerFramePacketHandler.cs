using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerPlayerFramePacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerPlayerFramePacketHandler> logger;
    private readonly ServerFrameDistributor frameDistributor;
    private readonly IOptionsMonitor<KickReasonOptions> kickReasons;

    public ServerPlayerFramePacketHandler(
        ILogger<ServerPlayerFramePacketHandler> logger,
        ServerFrameDistributor frameDistributor,
        IOptionsMonitor<KickReasonOptions> kickReasons
    )
    {
        this.logger = logger;
        this.frameDistributor = frameDistributor;
        this.kickReasons = kickReasons;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketPlayerFrame>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketPlayerFrame packet)
    {
        if (player.State is null)
        {
            logger.LogError(AppEvents.Game, "Received a player frame from {p} but there is no initial state.", player.Info);
            player.Endpoint.Disconnect(DisconnectReason.InvalidPacketWithState);
            return;
        }
        else if (!player.Location.IsInMap)
        {
            logger.LogError(AppEvents.Game, "Player {p} is not in a map but sent a player frame packet.", player.Info);
            player.Endpoint.Disconnect(DisconnectReason.InvalidPacketWithState);
            return;
        }

        PlayerStateDelta delta = packet.StateDelta;
        if (!PlayerPacketValidator.HasValidFollowerCount(delta))
        {
            logger.LogWarning(AppEvents.Game, "Player {p} sent too many followers in a frame.", player.Info);
            player.Endpoint.Disconnect(
                DisconnectReason.Kicked,
                kickReasons.CurrentValue.Get(player.LanguageCode).TooManyFollowers
            );
            return;
        }

        ServerMap map = player.Channel.Maps[player.Location.Map];
        using (map.StateLock.AcquireReadLock())
        {
            player.State.ApplyDelta(delta);
            // A joining player must see this frame either in its baseline or after it, not both.
            frameDistributor.QueueFrame(player, map, packet);
        }
    }
}
