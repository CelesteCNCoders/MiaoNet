using System.Globalization;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

/// <summary>
/// Tracks the requests of one session until they are answered, canceled, time out or the
/// session ends. Every request resolves exactly once: whichever operation removes an entry
/// from the table owns its completion.
/// </summary>
internal sealed class PendingRequestManager
{
    // Task.Delay accepts at most uint.MaxValue - 1 milliseconds.
    internal static readonly TimeSpan MaximumTimeout = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    private sealed class PendingRequest
    {
        public required Type ExpectedType { get; init; }
        public required Action<IPacketResponse> OnMatched { get; init; }
        public required Action<RequestResultKind, ConnectionEnd?> OnFailed { get; init; }
        public required CancellationTokenSource TimeoutSource { get; init; }
        public CancellationTokenRegistration CancellationRegistration { get; set; }
    }

    private readonly object gate = new();
    private readonly Dictionary<int, PendingRequest> pending = new();
    private readonly TimeProvider timeProvider;

    // Published exactly once by FailAll so post-close requests report the real end.
    private readonly TaskCompletionSource<ConnectionEnd> terminalEndTcs =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int currentRequestID;
    private bool admissionClosed;
    private bool terminalPublished;

    internal PendingRequestManager(TimeProvider? timeProvider = null)
        => this.timeProvider = timeProvider ?? TimeProvider.System;

    internal int PendingCount
    {
        get
        {
            lock (gate)
                return pending.Count;
        }
    }

    /// <summary>
    /// Registers the request, then hands its id to <paramref name="trySend"/>. Registering
    /// first guarantees a response can never arrive without a matching entry.
    /// </summary>
    internal Task<RequestResult<TResponse>> RequestAsync<TResponse>(
        IPacketRequest<TResponse> packet,
        TimeSpan timeout,
        CancellationToken token,
        Func<int, bool> trySend
    ) where TResponse : IPacketResponse
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(trySend);
        if (timeout <= TimeSpan.Zero || timeout > MaximumTimeout)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout),
                timeout,
                string.Format(CultureInfo.InvariantCulture, ClientSharedSR.RequestTimeoutMustBePositiveAndAtMost, MaximumTimeout)
            );
        }

        TaskCompletionSource<RequestResult<TResponse>> completionTcs;
        CancellationTokenSource timeoutSource;
        CancellationToken timeoutToken;

        int id;
        lock (gate)
        {
            if (admissionClosed)
                return AwaitTerminalEndAsync<TResponse>();

            if (token.IsCancellationRequested)
                return Task.FromResult(RequestResult<TResponse>.Canceled);

            completionTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            timeoutSource = new();
            // Captured before the entry is published: the timeout path must never touch a
            // source that a racing cancellation may already have disposed.
            timeoutToken = timeoutSource.Token;
            id = ++currentRequestID;

            pending.Add(id, new PendingRequest
            {
                ExpectedType = typeof(TResponse),
                TimeoutSource = timeoutSource,
                OnMatched = response
                    => completionTcs.TrySetResult(RequestResult<TResponse>.Success((TResponse)response)),
                OnFailed = (kind, end) => completionTcs.TrySetResult(
                    kind switch
                    {
                        RequestResultKind.TimedOut => RequestResult<TResponse>.TimedOut,
                        RequestResultKind.Canceled => RequestResult<TResponse>.Canceled,
                        _ => RequestResult<TResponse>.ConnectionEnded(end!),
                    }
                ),
            });
        }

        if (token.CanBeCanceled)
        {
            CancellationTokenRegistration registration = RegisterCancellation(id, token);

            bool stored;
            lock (gate)
            {
                stored = pending.TryGetValue(id, out PendingRequest? entry);
                if (stored)
                    entry!.CancellationRegistration = registration;
            }

            if (!stored)
            {
                // The token fired while registering and already resolved the request.
                registration.Dispose();
                return completionTcs.Task;
            }
        }

        _ = ExpireAsync(id, timeout, timeoutToken);

        // Send admission is serialized with cancellation: an entry already taken by a
        // racing cancel/timeout must not put a packet on the wire.
        lock (gate)
        {
            if (!pending.ContainsKey(id))
                return completionTcs.Task;

            if (!trySend(id))
            {
                // The send channel is closed, so nothing can leave this session anymore. The
                // entry stays behind for the terminal path to resolve with the real end.
                admissionClosed = true;
            }
        }

        return completionTcs.Task;
    }

    /// <summary>
    /// Called by the receive side before any packet-specific handling. A matching response
    /// is completed here; an unknown id is reported; a wrong packet type leaves the entry
    /// pending and must terminate the session.
    /// </summary>
    internal ResponseMatch TakeResponse(int requestId, IContextualPacket packet, out string? protocolError)
    {
        protocolError = null;

        PendingRequest entry;
        lock (gate)
        {
            if (!pending.TryGetValue(requestId, out entry!))
                return ResponseMatch.Unknown;

            if (packet.GetType() != entry.ExpectedType)
            {
                protocolError = string.Format(
                    CultureInfo.InvariantCulture,
                    ClientSharedSR.ResponseCarriesUnexpectedPacketType,
                    requestId,
                    packet.GetType(),
                    entry.ExpectedType
                );
                return ResponseMatch.WrongType;
            }

            pending.Remove(requestId);
        }

        Release(entry, fromCancellationCallback: false);
        entry.OnMatched((IPacketResponse)packet);
        return ResponseMatch.Matched;
    }

    /// <summary>Stops admitting new requests; in-flight ones keep their own outcome.</summary>
    internal void CloseAdmission()
    {
        lock (gate)
            admissionClosed = true;
    }

    /// <summary>Resolves every outstanding and future request with the end of the session.</summary>
    internal void FailAll(ConnectionEnd end)
    {
        ArgumentNullException.ThrowIfNull(end);

        List<PendingRequest> entries;
        lock (gate)
        {
            admissionClosed = true;
            if (terminalPublished)
                return;

            terminalPublished = true;
            entries = [.. pending.Values];
            pending.Clear();
        }

        foreach (PendingRequest entry in entries)
        {
            Release(entry, fromCancellationCallback: false);
            entry.OnFailed(RequestResultKind.ConnectionEnded, end);
        }

        terminalEndTcs.TrySetResult(end);
    }

    private CancellationTokenRegistration RegisterCancellation(int id, CancellationToken token)
        => token.Register(
            static state =>
            {
                var (manager, requestID) = ((PendingRequestManager, int))state!;
                manager.OnCanceled(requestID);
            },
            (this, id)
        );

    private async Task<RequestResult<TResponse>> AwaitTerminalEndAsync<TResponse>()
        where TResponse : IPacketResponse
        => RequestResult<TResponse>.ConnectionEnded(await terminalEndTcs.Task.ConfigureAwait(false));

    private async Task ExpireAsync(int id, TimeSpan timeout, CancellationToken timeoutToken)
    {
        try
        {
            await Task.Delay(timeout, timeProvider, timeoutToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Answered, canceled or terminated first; that owner already released it.
            return;
        }

        if (!TryTake(id, out PendingRequest entry, fromCancellationCallback: false))
            return;

        entry.OnFailed(RequestResultKind.TimedOut, null);
    }

    private void OnCanceled(int id)
    {
        if (TryTake(id, out PendingRequest entry, fromCancellationCallback: true))
            entry.OnFailed(RequestResultKind.Canceled, null);
    }

    private bool TryTake(int id, out PendingRequest entry, bool fromCancellationCallback)
    {
        lock (gate)
        {
            if (!pending.Remove(id, out entry!))
                return false;
        }

        Release(entry, fromCancellationCallback);
        return true;
    }

    private static void Release(PendingRequest entry, bool fromCancellationCallback)
    {
        // Disposing the registration that is currently running deadlocks, so the
        // cancellation path leaves its own registration alone.
        if (!fromCancellationCallback)
            entry.CancellationRegistration.Dispose();

        entry.TimeoutSource.Cancel();
        entry.TimeoutSource.Dispose();
    }
}
