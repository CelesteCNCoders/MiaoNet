using System.Diagnostics;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerHeartbeat : IDisposable
{
    private readonly ILogger<ServerHeartbeat> logger;
    private readonly ServerState serverState;
    private readonly PeriodicTimer timer;
    private readonly Stopwatch stopwatch;
    private readonly int timeoutThreshold;
    private readonly ServerPacketBroadcaster broadcaster;

    public ServerHeartbeat(
        ILogger<ServerHeartbeat> logger,
        ServerState serverState,
        TimeSpan period,
        int timeoutThreshold,
        ServerPacketBroadcaster broadcaster
    )
    {
        this.logger = logger;
        this.serverState = serverState;
        this.timeoutThreshold = timeoutThreshold;
        this.broadcaster = broadcaster;
        timer = new(period);
        stopwatch = Stopwatch.StartNew();
    }

    public async Task RunAsync(CancellationToken token)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(token))
                await RunRoundAsync(token);
        }
        catch (OperationCanceledException e) when (e.CancellationToken == token)
        {
            logger.LogInformation(AppEvents.Server, "Heartbeat task cancelled.");
        }
        catch (Exception e)
        {
            logger.LogCritical(AppEvents.Server, e, "Connection heartbeat handler stopped unexpectedly.");
            throw;
        }
    }

    internal async Task RunRoundAsync(CancellationToken token)
    {
        List<(Task<TimeSpan?> Response, ServerPlayer Player)> requests = [];
        serverState.StateLock.EnterReadLock();
        try
        {
            foreach (var player in serverState.Players.Values)
                requests.Add((PingForAsync(player, timeoutThreshold, token), player));
        }
        finally
        {
            serverState.StateLock.ExitReadLock();
        }

        await Task.WhenAll(requests.Select(r => r.Response));

        serverState.StateLock.EnterReadLock();
        try
        {
            var onlineRequests = requests
                .Where(r => serverState.Players.TryGetValue(r.Player.ID, out var online) && ReferenceEquals(online, r.Player));

            // Latency is channel-scoped: each channel only receives the pings of its current players.
            foreach (var group in onlineRequests.GroupBy(r => r.Player.Channel))
            {
                PacketPingData pingData = new(
                    group.Where(r => r.Response.Result is not null)
                        .Select(r => (r.Player.ID, (int)r.Response.Result!.Value.TotalMilliseconds))
                        .ToList()
                );
                broadcaster.Queue(pingData, group.Key.Players);
            }
        }
        finally
        {
            serverState.StateLock.ExitReadLock();
        }
    }

    public void Dispose() => timer.Dispose();

    private async Task<TimeSpan?> PingForAsync(ServerPlayer player, int timeout, CancellationToken token)
    {
        var start = stopwatch.Elapsed;
        var result = await player.Endpoint.RequestAsync(new PacketPing(), TimeSpan.FromMilliseconds(timeout), token);
        token.ThrowIfCancellationRequested();
        if (result.Kind == ServerRequestResultKind.Success)
            return stopwatch.Elapsed - start;
        if (result.Kind is ServerRequestResultKind.TimedOut or ServerRequestResultKind.RequestLimitExceeded)
        {
            logger.LogInformation(AppEvents.Connection, "Heartbeat failed for {p}: {result}.", player, result.Kind);
            player.Endpoint.Disconnect(DisconnectReason.Timeout);
        }
        return null;
    }
}
