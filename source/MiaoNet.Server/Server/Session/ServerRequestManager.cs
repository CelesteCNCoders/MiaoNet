using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerRequestManager
{
    internal enum ResponseLookupResult
    {
        Matched,
        UnknownRequest,
        UnexpectedResponseType
    }

    private sealed record PendingRequest(
        Type ExpectedResponseType,
        Action<ServerRequestResultKind, IPacketResponse?> Complete,
        CancellationTokenSource Cancellation
);

    internal const int MaxPendingRequests = 64;


    private readonly ILogger<ServerRequestManager> logger;
    private readonly string playerName; // for logger
    private readonly ConcurrentDictionary<int, PendingRequest> pendingRequests = new();

    private int currentRequestID;
    private int pendingRequestCount;

    internal ServerRequestManager(string playerName, ILogger<ServerRequestManager> logger)
    {
        this.playerName = playerName;
        this.logger = logger;
    }

    // Registration and enqueue are serialized by the session. Start observation only after releasing its send lock.
    internal bool TryRegister<TResponse>(Action<ServerRequestResult<TResponse>> callback, TimeSpan timeout,
        CancellationToken cancellationToken, out int id, out Task deadline) where TResponse : IPacketResponse
    {
        if (Volatile.Read(ref pendingRequestCount) >= MaxPendingRequests)
        {
            id = default;
            deadline = Task.CompletedTask;
            return false;
        }

        id = ++currentRequestID;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline = Task.Delay(timeout, cancellation.Token);
        PendingRequest pending = new(typeof(TResponse), (kind, response) =>
            Notify(callback, new(kind, response is null ? default : (TResponse)response)), cancellation);
        Interlocked.Increment(ref pendingRequestCount);
        if (!pendingRequests.TryAdd(id, pending))
        {
            Interlocked.Decrement(ref pendingRequestCount);
            cancellation.Dispose();
            throw new InvalidOperationException($"Duplicate request id {id}.");
        }
        return true;
    }

    internal void Notify<TResponse>(Action<ServerRequestResult<TResponse>> callback, ServerRequestResult<TResponse> result)
        where TResponse : IPacketResponse
    {
        try
        {
            callback(result);
        }
        catch (Exception e)
        {
            logger.LogError(AppEvents.Connection, e, "Request completion failed for {player}.", playerName);
        }
    }

    internal void CancelUnsent(int id)
        => TryTakePendingRequest(id, out _);

    internal ResponseLookupResult CompleteResponse(int id, IPacketResponse response, out Type? expectedType)
    {
        expectedType = null;
        if (!TryTakePendingRequest(id, out var pending))
            return ResponseLookupResult.UnknownRequest;

        expectedType = pending.ExpectedResponseType;
        if (!expectedType.IsInstanceOfType(response))
        {
            pending.Complete(ServerRequestResultKind.Invalid, null);
            return ResponseLookupResult.UnexpectedResponseType;
        }
        pending.Complete(ServerRequestResultKind.Success, response);
        return ResponseLookupResult.Matched;
    }

    internal async Task ObserveDeadlineAsync(int id, Task deadline)
    {
        try
        {
            await deadline;
        }
        catch (OperationCanceledException)
        {
            if (TryTakePendingRequest(id, out var canceled))
                canceled.Complete(ServerRequestResultKind.Canceled, null);
            return;
        }
        if (TryTakePendingRequest(id, out var expired))
            expired.Complete(ServerRequestResultKind.TimedOut, null);
    }

    private bool TryTakePendingRequest(int id, [NotNullWhen(true)] out PendingRequest? pending)
    {
        if (!pendingRequests.TryRemove(id, out pending))
            return false;
        Interlocked.Decrement(ref pendingRequestCount);
        pending.Cancellation.Cancel();
        pending.Cancellation.Dispose();
        return true;
    }

    internal void EndSession()
    {
        foreach (int id in pendingRequests.Keys)
            if (TryTakePendingRequest(id, out var pending))
                pending.Complete(ServerRequestResultKind.ConnectionEnded, null);
    }
}
