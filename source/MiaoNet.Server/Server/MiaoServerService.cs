using MiaoNet.Shared;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal sealed class MiaoServerService : BackgroundService
{
    private readonly ILogger<MiaoServerService> logger;
    private readonly IOptions<MiaoServerOptions> options;
    private readonly INetworkListener networkListener;
    private readonly ServerConnectionDispatcher connectionDispatcher;
    private readonly ServerHeartbeat heartbeat;
    private readonly IDisposable? announcementsChangeSubscription;

    public MiaoServerService(
        ILogger<MiaoServerService> logger,
        IOptions<MiaoServerOptions> options,
        IOptionsMonitor<AnnouncementsOptions> announcementsMonitor,
        INetworkListener networkListener,
        ServerConnectionDispatcher connectionDispatcher,
        ServerHeartbeat heartbeat
    )
    {
        this.logger = logger;
        this.options = options;
        this.networkListener = networkListener;
        this.connectionDispatcher = connectionDispatcher;
        this.heartbeat = heartbeat;
        announcementsChangeSubscription = announcementsMonitor.OnChange(
            (_, _) => logger.LogInformation(AppEvents.Server, "Announcements options reloaded.")
        );
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("MiaoNet Server v{v} starting...", Connection.Version.ToString(3));
        logger.LogInformation("Listening on {ep}.", options.Value.ListenEndPoint);
        networkListener.Listen();
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using CancellationTokenSource heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        Task heartbeatTask = heartbeat.RunAsync(heartbeatCancellation.Token);
        try
        {
            await connectionDispatcher.RunAsync(stoppingToken);
        }
        finally
        {
            await heartbeatCancellation.CancelAsync();
            await heartbeatTask;
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        announcementsChangeSubscription?.Dispose();
    }
}
