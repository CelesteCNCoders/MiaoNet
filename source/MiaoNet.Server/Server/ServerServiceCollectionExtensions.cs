using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal static class ServerServiceCollectionExtensions
{
    public static IServiceCollection AddMiaoServer(this IServiceCollection services)
    {
        services.AddSingleton<ServerState>();
        services.AddSingleton<AuthIDReservationRegistry>();
        services.AddSingleton<MiaoMetricsService>();
        services.AddSingleton(_ => ServerChatChannel.CreateDefaultChannels());
        services.AddSingleton<ServerPacketBroadcaster>();
        services.AddSingleton<ServerFrameDistributor>();
        services.AddSingleton<IServerPacketHandler, ServerPlayerGlobalFlagPacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerChannelMovePacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerPlayerFramePacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerPlayerLocationPacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerChatPacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerPlayerEventPacketHandler>();
        services.AddSingleton<IServerPacketHandler, ServerPlayerInteractionPacketHandler>();
        services.AddSingleton<IServerPacketHandler>(p => new ServerModSharePacketHandler(
            p.GetRequiredService<ILogger<ServerModSharePacketHandler>>(), p.GetRequiredService<ServerState>(),
            TimeSpan.FromMilliseconds(p.GetRequiredService<IOptions<MiaoServerOptions>>().Value.RequestTimeout)
        ));
        services.AddSingleton<IServerPacketHandler>(p => new ServerTeleportPacketHandler(
            p.GetRequiredService<ILogger<ServerTeleportPacketHandler>>(), p.GetRequiredService<ServerState>(),
            TimeSpan.FromMilliseconds(p.GetRequiredService<IOptions<MiaoServerOptions>>().Value.RequestTimeout)
        ));
        services.AddSingleton<ServerPacketProcessor>();
        services.AddSingleton<ServerPlayerRegistration>();
        services.AddSingleton(p =>
        {
            var options = p.GetRequiredService<IOptions<MiaoServerOptions>>().Value;
            return new ServerHeartbeat(
                p.GetRequiredService<ILogger<ServerHeartbeat>>(),
                p.GetRequiredService<ServerState>(),
                TimeSpan.FromMilliseconds(options.PingPeriod),
                options.HeartbeatTimeoutThreshold,
                p.GetRequiredService<ServerPacketBroadcaster>()
            );
        });
        services.AddSingleton(p => p.GetRequiredService<NetworkListenerFactory>()(
            p.GetRequiredService<IOptions<MiaoServerOptions>>().Value.ListenEndPoint));
        services.AddSingleton<ServerHandshakeHandler>();
        services.AddSingleton<ServerSessionRunner>();
        services.AddSingleton<HandshakeHandler>(p => p.GetRequiredService<ServerHandshakeHandler>().HandleAsync);
        services.AddSingleton<SessionRunner>(p => p.GetRequiredService<ServerSessionRunner>().RunAsync);
        services.AddSingleton<ServerConnectionDispatcher>();
        services.AddSingleton<IServerAdministration, ServerAdministration>();
        services.AddHostedService<MiaoServerService>();
        return services;
    }
}
