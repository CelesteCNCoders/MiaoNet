using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class ServerSessionRunner
{
    private readonly ILogger<ServerSessionRunner> logger;
    private readonly ILoggerFactory loggerFactory;
    private readonly ServerState serverState;
    private readonly ServerPacketProcessor packetProcessor;
    private readonly ServerPlayerRegistration playerRegistration;
    private readonly AuthIDReservationRegistry authIdReservations;
    private readonly MiaoMetricsService miaoMetricsService;
    private readonly ServerConnectionOptions connectionOptions;

    public ServerSessionRunner(
        ILogger<ServerSessionRunner> logger,
        ILoggerFactory loggerFactory,
        IOptions<MiaoServerOptions> options,
        ServerState serverState,
        ServerPacketProcessor packetProcessor,
        ServerPlayerRegistration playerRegistration,
        AuthIDReservationRegistry authIdReservations,
        MiaoMetricsService miaoMetricsService
    )
    {
        this.logger = logger;
        this.loggerFactory = loggerFactory;
        this.serverState = serverState;
        this.packetProcessor = packetProcessor;
        this.playerRegistration = playerRegistration;
        this.authIdReservations = authIdReservations;
        this.miaoMetricsService = miaoMetricsService;
        connectionOptions = new(
            TimeSpan.FromMilliseconds(options.Value.DisconnectTimeout),
            TimeSpan.FromSeconds(1.0 / options.Value.SendBatchFrequency),
            options.Value.SendBatchSize);
    }

    public async Task RunAsync(
        INetworkConnection connection,
        HandshakeResult handshakeResult,
        CancellationToken stoppingToken = default
    )
    {
        miaoMetricsService.RecordSession();

        string addr = connection.RemoteAddress;
        ServerConnectionLifecycle? lifecycle = null;
        try
        {
            ServerSession session = new(
                connection, serverState.MainChannel, serverState.AllocatePlayerID(), handshakeResult.PlayerInfo,
                handshakeResult.HandshakeData.LanguageCode,
                loggerFactory, connectionOptions, (player, envelope, packet) =>
                {
                    packetProcessor.HandlePacket(player, envelope, packet);
                    return ValueTask.CompletedTask;
                }, miaoMetricsService
            );
            ServerPlayer newPlayer = session.Player;
            logger.LogInformation(AppEvents.Connection, "{player} joined from {ep}.", newPlayer, addr);
            using CancellationTokenRegistration stopRegistration = stoppingToken.Register(
                () => session.Disconnect(DisconnectReason.Timeout)
            );
            lifecycle = new(
                () => playerRegistration.RemoveAndNotify(newPlayer),
                () => ReleaseAuthIDReservation(handshakeResult)
            );
            playerRegistration.Register(
                newPlayer,
                handshakeResult.HandshakeData.LanguageCode,
                lifecycle
            );

            await lifecycle.RunAsync(session.Start());
        }
        catch (Exception e)
        {
            logger.LogError(
                AppEvents.Connection, e,
                "Exception occurred for {player}@{addr}.",
                handshakeResult.PlayerInfo,
                addr
            );
        }
        finally
        {
            try
            {
                if (lifecycle is not null)
                    lifecycle.Finish();
                else
                    ReleaseAuthIDReservation(handshakeResult);
            }
            finally
            {
                connection.Dispose();
            }
        }
    }

    private void ReleaseAuthIDReservation(HandshakeResult handshakeResult)
    {
        if (handshakeResult.ReservedAuthID is int authId)
            authIdReservations.Release(authId);
    }
}
