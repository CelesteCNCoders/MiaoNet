using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerModSharePacketHandler : IServerPacketHandler
{
    private readonly ILogger<ServerModSharePacketHandler> logger;
    private readonly ServerState serverState;
    private readonly TimeSpan requestTimeout;

    public ServerModSharePacketHandler(
        ILogger<ServerModSharePacketHandler> logger,
        ServerState serverState,
        TimeSpan requestTimeout
    )
    {
        this.logger = logger;
        this.serverState = serverState;
        this.requestTimeout = requestTimeout;
    }

    public void Register(ServerPacketHandlerRegister register)
        => register.Register<PacketModShareRequest>(HandlePacket);

    private void HandlePacket(ServerPlayer player, PacketEnvelope envelope, PacketModShareRequest request)
    {
        ServerPlayer? target;
        PacketModShareResponse.Result? invalidRequest = null;
        using (serverState.StateLock.AcquireReadLock())
        {
            if (!serverState.Players.TryGetValue(request.TargetPlayerID, out target)
                || target.Channel != player.Channel)
            {
                invalidRequest = PacketModShareResponse.Result.NoSuchPlayer;
            }
            else if (!target.Location.IsInMap)
            {
                invalidRequest = PacketModShareResponse.Result.NotInMap;
            }
            else if (target.Location.Map != request.Map)
            {
                invalidRequest = PacketModShareResponse.Result.MapChanged;
            }
        }
        if (invalidRequest.HasValue)
        {
            Respond(invalidRequest.Value);
            return;
        }

        SafeGuard.Assert(target is not null);

        if (!target.Endpoint.TryRequest(
            new PacketModInfoRequest(request.Map, request.Language),
            OnModInfo,
            requestTimeout
        ))
        {
            Respond(PacketModShareResponse.Result.OtherDoesNotRespond);
        }

        void OnModInfo(ServerRequestResult<PacketModInfoResponse> result)
        {
            PacketModShareResponse.Result? staleResult = null;
            using (serverState.StateLock.AcquireReadLock())
            {
                if (!serverState.Players.TryGetValue(target.ID, out ServerPlayer? currentTarget)
                    || !ReferenceEquals(currentTarget, target)
                    || !serverState.Players.ContainsKey(player.ID)
                    || currentTarget.Channel != player.Channel)
                {
                    staleResult = PacketModShareResponse.Result.NoSuchPlayer;
                }
                else if (!currentTarget.Location.IsInMap)
                {
                    staleResult = PacketModShareResponse.Result.NotInMap;
                }
                else if (currentTarget.Location.Map != request.Map)
                {
                    staleResult = PacketModShareResponse.Result.MapChanged;
                }
            }
            if (staleResult.HasValue)
            {
                Respond(staleResult.Value);
                return;
            }

            if (result.Kind != ServerRequestResultKind.Success)
            {
                logger.LogInformation(AppEvents.Game, "Mod info request to {p} failed: {kind}.", target.Info, result.Kind);
                Respond(PacketModShareResponse.Result.OtherDoesNotRespond);
                return;
            }

            PacketModInfoResponse response = result.Response!;
            if (response.Status is PacketModInfoResponse.Result.MapChanged)
            {
                Respond(PacketModShareResponse.Result.MapChanged);
                return;
            }
            if (response.Status is PacketModInfoResponse.Result.NoModInfo)
            {
                Respond(PacketModShareResponse.Result.NoModInfo);
                return;
            }

            Respond(PacketModShareResponse.Result.Success, response.ModID, response.ModName, response.ModVersion);
        }

        void Respond(PacketModShareResponse.Result status, string modID = "", string modName = "", Version? modVersion = null)
            => player.Endpoint.TryRespond(envelope, new PacketModShareResponse(status, modID, modName, modVersion));
    }
}
