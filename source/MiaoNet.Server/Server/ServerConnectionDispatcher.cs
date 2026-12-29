using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

internal delegate Task<HandshakeResult?> HandshakeHandler(INetworkConnection connection, CancellationToken token);
internal delegate Task SessionRunner(INetworkConnection connection, HandshakeResult handshake, CancellationToken token);

internal sealed class ServerConnectionDispatcher
{
    private readonly ILogger<ServerConnectionDispatcher> logger;
    private readonly INetworkListener networkListener;
    private readonly SessionRunner handleConnectionAsync;
    private readonly HandshakeHandler handleHandshakeAsync;
    private readonly int handshakeTimeout;

    public ServerConnectionDispatcher(
        ILogger<ServerConnectionDispatcher> logger,
        INetworkListener networkListener,
        HandshakeHandler handleHandshakeAsync,
        IOptions<MiaoServerOptions> options,
        SessionRunner handleConnectionAsync
    )
    {
        this.logger = logger;
        this.networkListener = networkListener;
        this.handleHandshakeAsync = handleHandshakeAsync;
        handshakeTimeout = options.Value.HandshakeTimeout;
        this.handleConnectionAsync = handleConnectionAsync;
    }

    public async Task RunAsync(CancellationToken stoppingToken)
    {
        ConcurrentDictionary<Task, byte> activeTasks = new();
        using CancellationTokenSource dispatcherCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        CancellationToken token = dispatcherCancellation.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                IPendingNetworkConnection pending = await networkListener.AcceptAsync(token);
                var addr = pending.RemoteAddress;
                logger.LogInformation(AppEvents.Connection, "New client is trying to connect from {addr}.", addr);
                Task task = HandlePendingConnectionAsync(pending, token);
                activeTasks.TryAdd(task, 0);
                _ = task.ContinueWith(
                    completed =>
                    {
                        if (completed.Exception is Exception exception)
                            logger.LogError(AppEvents.Connection, exception, "Connection task failed unexpectedly.");
                        activeTasks.TryRemove(completed, out _);
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            logger.LogCritical(AppEvents.Server, e, "Connection listener stopped unexpectedly.");
            throw;
        }
        finally
        {
            try
            {
                await dispatcherCancellation.CancelAsync();
            }
            finally
            {
                try
                {
                    await Task.WhenAll(activeTasks.Keys);
                }
                catch (Exception)
                {
                    // Individual task failures are logged by their tracking continuations.
                }
            }
        }
    }

    private async Task HandlePendingConnectionAsync(IPendingNetworkConnection pendingConnection, CancellationToken token)
    {
        string addr = pendingConnection.RemoteAddress;
        INetworkConnection? networkConnection = null;
        HandshakeResult? handshakeResult;

        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(handshakeTimeout);
        var localToken = cts.Token;
        try
        {
            networkConnection = await pendingConnection.CompleteAsync(localToken);
            if (networkConnection is null)
            {
                logger.LogInformation(AppEvents.Connection, "{addr} is not a MiaoNet client.", addr);
                return;
            }

            handshakeResult = await handleHandshakeAsync(networkConnection, localToken);
            if (handshakeResult is null)
                return;
        }
        catch (OperationCanceledException e)
        when (e.CancellationToken == cts.Token)
        {
            networkConnection?.Dispose();
            logger.LogInformation(
                AppEvents.Connection,
                "{addr} handshake {reason}.",
                addr,
                token.IsCancellationRequested ? "cancelled" : "timed out"
            );
            return;
        }
        catch (Exception e)
        {
            networkConnection?.Dispose();
            logger.LogError(
                AppEvents.Connection, e,
                "Error while completing pending connection from {addr}.",
                addr
            );
            return;
        }
        finally
        {
            pendingConnection.Dispose();
        }

        try
        {
            await handleConnectionAsync(networkConnection, handshakeResult, token);
        }
        catch (OperationCanceledException e) when (token.IsCancellationRequested && e.CancellationToken == token)
        {
        }
        catch (Exception e)
        {
            logger.LogError(AppEvents.Connection, e, "Error while handling connection from {addr}.", addr);
        }
    }

}
