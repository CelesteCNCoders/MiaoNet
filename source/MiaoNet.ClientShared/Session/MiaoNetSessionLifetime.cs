using System.Net;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

/// <summary>Owns one connection attempt, its established session and all network resources until release.</summary>
public sealed class MiaoNetSessionLifetime : IDisposable, IAsyncDisposable
{
    private readonly object publicationGate = new();
    private readonly TaskCompletionSource<MiaoNetSession> established = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<ConnectionEnd> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource closeRequested = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int stage = -1;

    private MiaoNetSessionLifetime() { }

    /// <summary>The most recent establishment stage, or null before establishment starts.</summary>
    public ConnectionEstablishStage? Stage
    {
        get
        {
            int value = Volatile.Read(ref stage);
            return value < 0 ? null : (ConnectionEstablishStage)value;
        }
    }

    /// <summary>Provides the session after the initial snapshot, or reports establishment failure or cancellation.</summary>
    public Task<MiaoNetSession> Established => established.Task;

    /// <summary>Completes without faulting after release, including when establishment failed or was cancelled.</summary>
    public Task<ConnectionEnd> Completion => completion.Task;

    public static MiaoNetSessionLifetime Start(ClientConnectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.ConnectTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options), ClientSharedSR.ConnectTimeoutMustBePositive);
        if (options.IdleTimeout <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(options), ClientSharedSR.IdleTimeoutMustBePositive);

        MiaoNetSessionLifetime lifetime = new();
        Thread thread = new(() => lifetime.SessionThread(options))
        {
            Name = $"MiaoNet Session {options.Host}:{options.Port}",
            IsBackground = true,
        };
        thread.Start();
        return lifetime;
    }

    /// <summary>Stops admission and signals shutdown at any stage. Thread-safe and idempotent, without waiting for I/O.</summary>
    public void RequestClose()
    {
        // Either publication loses, or we can close the published session before returning.
        lock (publicationGate)
            closeRequested.TrySetResult();

        if (Established.IsCompletedSuccessfully)
            Established.Result.StopAcceptingWork();
    }

    public void Dispose() => RequestClose();

    public async ValueTask DisposeAsync()
    {
        RequestClose();
        await Completion.ConfigureAwait(false);
    }

    private void SessionThread(ClientConnectionOptions options)
    {
        SingleThreadedSynchronizationContext context = new();
        SynchronizationContext.SetSynchronizationContext(context);
        Task<ConnectionEnd> run = RunAsync(options);
        context.ProcessLoop(run);

        ConnectionEnd end;
        try
        {
            end = run.GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            end = new(ConnectionEndKind.Error, null, e);
        }

        if (Established.IsCompletedSuccessfully)
        {
            Established.Result.Finish(end);
        }
        else if (end.Kind == ConnectionEndKind.Cancelled)
        {
            established.SetCanceled();
        }
        else
        {
            established.SetException(end.Error!);
            // Callers closing during establishment may only observe Completion, which carries the same error.
            _ = Established.Exception;
        }
        completion.SetResult(end);
    }

    private async Task<ConnectionEnd> RunAsync(ClientConnectionOptions options)
    {
        if (closeRequested.Task.IsCompleted)
            return new(ConnectionEndKind.Cancelled, null, null);

        MiaoNetSession session;
        using (CancellationTokenSource connectCts = new(options.ConnectTimeout))
        {
            Task<MiaoNetSession> attempt = EstablishAsync(options, connectCts.Token);
            // An explicit close cancels pending I/O on this thread even if the caller stops polling.
            if (await Task.WhenAny(attempt, closeRequested.Task) == closeRequested.Task)
                connectCts.Cancel();

            try
            {
                session = await attempt;
            }
            catch (OperationCanceledException) when (closeRequested.Task.IsCompleted)
            {
                return new(ConnectionEndKind.Cancelled, null, null);
            }
        }

        using (session.Transport)
        {
            lock (publicationGate)
            {
                if (closeRequested.Task.IsCompleted)
                    return new(ConnectionEndKind.Cancelled, null, null);

                established.SetResult(session);
            }
            return await session.ServeAsync(options.IdleTimeout, closeRequested.Task);
        }
    }

    private async Task<MiaoNetSession> EstablishAsync(ClientConnectionOptions options, CancellationToken token)
    {
        ConnectionEstablishStage current = ConnectionEstablishStage.Tcp;
        MiaoServerConnection? connection = null;
        try
        {
            ReportStage(ConnectionEstablishStage.Tcp);
            EndPoint endpoint = IPAddress.TryParse(options.Host, out IPAddress? address)
                ? new IPEndPoint(address, options.Port)
                : new DnsEndPoint(options.Host, options.Port);
            connection = await MiaoServerConnection.ConnectAsync(endpoint, options.Host, options.CheckRevocation, token, ReportStage);

            ReportStage(ConnectionEstablishStage.VersionCheck);
            Version localVersion = Connection.Version;
            Version? remoteVersion = await connection.CheckVersionAsync(localVersion, token);
            if (remoteVersion is not null)
            {
                throw new ConnectionException(current,
                    $"Server requires version {remoteVersion.ToString(3)}, local is {localVersion.ToString(3)}.")
                {
                    FailureKind = ConnectionFailureKind.VersionMismatch,
                    RemoteVersion = remoteVersion,
                };
            }

            ReportStage(ConnectionEstablishStage.Authenticating);
            HandshakeAckData ack = await connection.HandshakeAsync(options.Handshake, token);
            AuthenticationResultType authResult = ack.AuthenticationResultType;
            if (authResult is not AuthenticationResultType.Success)
            {
                throw new ConnectionException(current, ack.DeniedReason ?? $"Authentication failed: {authResult}.")
                {
                    FailureKind = ConnectionFailureKind.AuthenticationFailed,
                    AuthenticationResult = authResult,
                    DeniedReason = ack.DeniedReason,
                };
            }

            ReportStage(ConnectionEstablishStage.Initializing);
            EnvelopedPacket? first = await connection.ReadAsync(new byte[Connection.PacketHeaderSize], token);
            if (first?.Packet is not PacketClientInitial initial)
            {
                throw new ConnectionException(current, first is null
                    ? "Server closed the connection before sending the initial snapshot."
                    : $"Server sent an unexpected initial packet {first.Value.Packet.GetType()}.")
                {
                    FailureKind = ConnectionFailureKind.InvalidInitialData,
                };
            }

            if (initial.ProtocolIDs.Length != options.Handshake.NetMods.Count)
            {
                throw new ConnectionException(current, ClientSharedSR.UnexpectedNetModProtocolCount)
                {
                    FailureKind = ConnectionFailureKind.InvalidInitialData,
                };
            }

            MiaoNetSession session = new(connection, initial, ack);
            connection = null;
            return session;
        }
        catch (OperationCanceledException) when (closeRequested.Task.IsCompleted)
        {
            throw;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new ConnectionException(current, "Connection establishment timed out.")
            {
                FailureKind = ConnectionFailureKind.TimedOut,
            };
        }
        catch (Exception e) when (e is not ConnectionException)
        {
            throw new ConnectionException(current, e.Message, e);
        }
        finally
        {
            connection?.Dispose();
        }

        void ReportStage(ConnectionEstablishStage next)
        {
            current = next;
            Volatile.Write(ref stage, (int)next);
            options.StageChanged?.Invoke(next);
        }
    }
}
