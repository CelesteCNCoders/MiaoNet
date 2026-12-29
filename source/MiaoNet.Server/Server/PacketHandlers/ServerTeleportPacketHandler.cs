using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerTeleportPacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerTeleportPacketHandler> logger;
    private readonly ServerState serverState;
    private readonly TimeSpan requestTimeout;

    public ServerTeleportPacketHandler(ILogger<ServerTeleportPacketHandler> logger, ServerState serverState, TimeSpan requestTimeout)
    {
        this.logger = logger;
        this.serverState = serverState;
        this.requestTimeout = requestTimeout;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketTeleportRequest>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketTeleportRequest request)
    {
        if (serverState.Players.TryGetValue(request.TargetPlayerID, out var target)
            && target.Channel == player.Channel)
        {
            logger.LogInformation(AppEvents.Game, "{p} is requesting to teleport to {p2}.", player.Info, target.Info);
            if (!target.Endpoint.TryRequest(new PacketBeTeleportedRequest(player.ID), OnOtherResponse, requestTimeout))
                RespondUnavailable(ServerRequestResultKind.ConnectionEnded);

            void OnOtherResponse(ServerRequestResult<PacketBeTeleportedResponse> result)
            {
                if (result.Kind != ServerRequestResultKind.Success)
                {
                    RespondUnavailable(result.Kind);
                    return;
                }

                var response = result.Response!;
                if (response.Accepted)
                {
                    logger.LogInformation(AppEvents.Game, "{p}'s teleport request to {p2} was accepted.", player.Info, target.Info);
                    player.Endpoint.TryRespond(
                        envelope,
                        new PacketTeleportResponse(PacketTeleportResponse.TeleportFailedReason.None, response.Session)
                    );
                    return;
                }

                logger.LogInformation(AppEvents.Game, "{p}'s teleport request to {p2} was rejected.", player.Info, target.Info);
                player.Endpoint.TryRespond(
                    envelope,
                    new PacketTeleportResponse(PacketTeleportResponse.TeleportFailedReason.OtherDenied, null)
                );
            }

            void RespondUnavailable(ServerRequestResultKind kind)
            {
                logger.LogInformation(AppEvents.Game, "{p}'s teleport request to {p2} failed: {kind}.", player.Info, target.Info, kind);
                player.Endpoint.TryRespond(
                    envelope,
                    new PacketTeleportResponse(PacketTeleportResponse.TeleportFailedReason.OtherDoesNotResponse, null)
                );
            }
        }
        else
        {
            logger.LogInformation(
                AppEvents.Game,
                "{p} is requesting to teleport to player (id {id}), which does not exist.",
                player.Info,
                request.TargetPlayerID
            );
            player.Endpoint.TryRespond(
                envelope,
                new PacketTeleportResponse(PacketTeleportResponse.TeleportFailedReason.NoSuchPlayer, null)
            );
        }
    }
}
