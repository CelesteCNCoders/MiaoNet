using Microsoft.Extensions.Time.Testing;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class PendingRequestManagerTests
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly PacketTeleportRequest Teleport = new(1);

    private static Task<RequestResult<PacketTeleportResponse>> SendTeleport(
        PendingRequestManager manager,
        TimeSpan? timeout = null,
        CancellationToken token = default,
        Func<int, bool>? trySend = null
    )
        => manager.RequestAsync(
            Teleport,
            timeout ?? DefaultTimeout,
            token,
            trySend ?? (_ => true)
        );

    private static Task<RequestResult<PacketPong>> SendPing(
        PendingRequestManager manager,
        TimeSpan? timeout = null,
        CancellationToken token = default
    )
        => manager.RequestAsync(new PacketPing(), timeout ?? DefaultTimeout, token, _ => true);

    private static PacketTeleportResponse TeleportFailed()
        => new(PacketTeleportResponse.TeleportFailedReason.NoSuchPlayer, null);

    [TestMethod]
    public void RejectsInvalidArgumentsWithoutConsumingCapacity()
    {
        PendingRequestManager manager = new();

        Assert.ThrowsExactly<ArgumentNullException>(
            () => manager.RequestAsync<PacketTeleportResponse>(null!, DefaultTimeout, default, _ => true)
        );
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => SendTeleport(manager, TimeSpan.Zero)
        );
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => SendTeleport(manager, TimeSpan.FromTicks(-1))
        );
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => SendTeleport(manager, PendingRequestManager.MaximumTimeout + TimeSpan.FromMilliseconds(1))
        );

        Assert.AreEqual(0, manager.PendingCount);
    }

    [TestMethod]
    public async Task MatchingResponse_CompletesTheRequestOnce()
    {
        PendingRequestManager manager = new();
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager);
        PacketTeleportResponse response = TeleportFailed();

        Assert.AreEqual(ResponseMatch.Matched, manager.TakeResponse(1, response, out string? protocolError));
        Assert.IsNull(protocolError);

        RequestResult<PacketTeleportResponse> result = await request;
        Assert.AreEqual(RequestResultKind.Success, result.Kind);
        Assert.AreSame(response, result.Response);
        Assert.AreEqual(0, manager.PendingCount);

        Assert.AreEqual(ResponseMatch.Unknown, manager.TakeResponse(1, response, out _));
    }

    [TestMethod]
    public void UnknownResponse_IsReportedWithoutCompletingAnything()
    {
        PendingRequestManager manager = new();
        _ = SendTeleport(manager);

        Assert.AreEqual(ResponseMatch.Unknown, manager.TakeResponse(42, new PacketPong(), out string? protocolError));
        Assert.IsNull(protocolError);
        Assert.AreEqual(1, manager.PendingCount);
    }

    [TestMethod]
    public void WrongResponseType_LeavesTheRequestPending()
    {
        PendingRequestManager manager = new();
        _ = SendTeleport(manager);

        Assert.AreEqual(ResponseMatch.WrongType, manager.TakeResponse(1, new PacketPong(), out string? protocolError));
        Assert.IsNotNull(protocolError);
        StringAssert.Contains(protocolError, nameof(PacketPong), StringComparison.Ordinal);
        StringAssert.Contains(protocolError, nameof(PacketTeleportResponse), StringComparison.Ordinal);
        Assert.AreEqual(1, manager.PendingCount);
    }

    [TestMethod]
    public async Task Timeout_CompletesWithTimedOut()
    {
        FakeTimeProvider time = new();
        PendingRequestManager manager = new(time);
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager);

        time.Advance(DefaultTimeout);

        RequestResult<PacketTeleportResponse> result = await request;
        Assert.AreEqual(RequestResultKind.TimedOut, result.Kind);
        Assert.AreEqual(0, manager.PendingCount);
    }

    [TestMethod]
    public async Task AlreadyCanceledToken_CompletesImmediatelyWithoutSending()
    {
        PendingRequestManager manager = new();
        using CancellationTokenSource cts = new();
        cts.Cancel();
        bool sent = false;

        RequestResult<PacketTeleportResponse> result = await SendTeleport(
            manager,
            token: cts.Token,
            trySend: _ => sent = true
        );

        Assert.AreEqual(RequestResultKind.Canceled, result.Kind);
        Assert.IsFalse(sent);
        Assert.AreEqual(0, manager.PendingCount);
    }

    [TestMethod]
    public async Task CancelingLater_CompletesWithCanceled()
    {
        PendingRequestManager manager = new();
        using CancellationTokenSource cts = new();
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager, token: cts.Token);

        cts.Cancel();

        RequestResult<PacketTeleportResponse> result = await request;
        Assert.AreEqual(RequestResultKind.Canceled, result.Kind);
        Assert.AreEqual(0, manager.PendingCount);

        Assert.AreEqual(ResponseMatch.Unknown, manager.TakeResponse(1, TeleportFailed(), out _));
    }

    [TestMethod]
    public async Task FailAll_PropagatesTheEndToEveryRequest()
    {
        PendingRequestManager manager = new();
        Task<RequestResult<PacketTeleportResponse>> first = SendTeleport(manager);
        Task<RequestResult<PacketPong>> second = SendPing(manager);
        ConnectionEndInfo end = new(ConnectionEndKind.RemoteDisconnect, "bye", null);

        manager.FailAll(end);

        RequestResult<PacketTeleportResponse> firstResult = await first;
        RequestResult<PacketPong> secondResult = await second;
        Assert.AreEqual(RequestResultKind.ConnectionEnded, firstResult.Kind);
        Assert.AreSame(end, firstResult.End);
        Assert.AreEqual(RequestResultKind.ConnectionEnded, secondResult.Kind);
        Assert.AreSame(end, secondResult.End);
        Assert.AreEqual(0, manager.PendingCount);
    }

    [TestMethod]
    public async Task FailAll_OnlyTheFirstEndWins()
    {
        PendingRequestManager manager = new();
        ConnectionEndInfo first = new(ConnectionEndKind.Closed, null, null);
        ConnectionEndInfo second = new(ConnectionEndKind.Error, "late", null);

        manager.FailAll(first);
        manager.FailAll(second);

        RequestResult<PacketTeleportResponse> result = await SendTeleport(manager);
        Assert.AreEqual(RequestResultKind.ConnectionEnded, result.Kind);
        Assert.AreSame(first, result.End);
    }

    [TestMethod]
    public async Task RequestsAfterClosingAdmission_WaitForTheRealEnd()
    {
        PendingRequestManager manager = new();
        manager.CloseAdmission();

        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager);
        Assert.IsFalse(request.IsCompleted);

        ConnectionEndInfo end = new(ConnectionEndKind.RemoteDisconnect, "kicked", null)
        {
            RemoteReason = DisconnectReason.Kicked,
        };
        manager.FailAll(end);

        RequestResult<PacketTeleportResponse> result = await request;
        Assert.AreEqual(RequestResultKind.ConnectionEnded, result.Kind);
        Assert.AreSame(end, result.End);
    }

    [TestMethod]
    public async Task FailedEnqueue_ClosesAdmissionAndLetsTheEndResolveTheRequest()
    {
        PendingRequestManager manager = new();
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager, trySend: _ => false);

        Assert.AreEqual(1, manager.PendingCount);
        Assert.IsFalse(request.IsCompleted);

        ConnectionEndInfo end = new(ConnectionEndKind.Closed, null, null);
        manager.FailAll(end);

        Assert.AreEqual(RequestResultKind.ConnectionEnded, (await request).Kind);
    }

    [TestMethod]
    public async Task CompetingCompletions_ProduceOneOutcome()
    {
        FakeTimeProvider time = new();
        PendingRequestManager manager = new(time);
        using CancellationTokenSource cts = new();
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager, token: cts.Token);

        PacketTeleportResponse response = TeleportFailed();
        Assert.AreEqual(ResponseMatch.Matched, manager.TakeResponse(1, response, out _));
        cts.Cancel();
        time.Advance(DefaultTimeout);

        RequestResult<PacketTeleportResponse> result = await request;
        Assert.AreEqual(RequestResultKind.Success, result.Kind);
        Assert.AreEqual(0, manager.PendingCount);
    }

    [TestMethod]
    public async Task TimeoutRacingResponse_LeavesTheLateResponseUnknown()
    {
        FakeTimeProvider time = new();
        PendingRequestManager manager = new(time);
        Task<RequestResult<PacketTeleportResponse>> request = SendTeleport(manager);

        time.Advance(DefaultTimeout);
        Assert.AreEqual(RequestResultKind.TimedOut, (await request).Kind);

        Assert.AreEqual(ResponseMatch.Unknown, manager.TakeResponse(1, TeleportFailed(), out _));
    }
}
