using Celeste.Mod.MiaoNet;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class MainThreadRequestAdapterTests
{
    [TestMethod]
    public void Update_DeliversResponseOnCallingThreadOnce()
    {
        MainThreadRequestAdapter adapter = new();
        TaskCompletionSource<RequestResult<PacketPong>> completionTcs = new();
        PacketPong response = new();
        int calls = 0;
        int threadId = Environment.CurrentManagedThreadId;
        adapter.Track(completionTcs.Task, () => true, result =>
        {
            calls++;
            Assert.AreEqual(threadId, Environment.CurrentManagedThreadId);
            Assert.IsTrue(result.TryGetResponse(out var actual));
            Assert.AreSame(response, actual);
        });

        adapter.Update();
        Assert.AreEqual(0, calls);
        completionTcs.SetResult(RequestResult<PacketPong>.Success(response));
        adapter.Update();
        adapter.Update();
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void Disconnect_ReplacesUndeliveredResultsAndIgnoresLateCompletion()
    {
        MainThreadRequestAdapter adapter = new();
        TaskCompletionSource<RequestResult<PacketPong>> completionTcs = new();
        List<RequestResultKind> outcomes = [];
        adapter.Track(completionTcs.Task, () => true, result => outcomes.Add(result.Kind));
        adapter.Track(Task.FromResult(RequestResult<PacketPong>.Success(new())),
            () => true, result => outcomes.Add(result.Kind));

        adapter.Disconnect();
        completionTcs.SetResult(RequestResult<PacketPong>.Success(new()));
        adapter.Update();
        adapter.Disconnect();

        CollectionAssert.AreEqual(
            new[] { RequestResultKind.ConnectionEnded, RequestResultKind.ConnectionEnded }, outcomes);
    }

    [TestMethod]
    public void Update_DisconnectDuringCallbackNotifiesRemainingRequestsOnce()
    {
        MainThreadRequestAdapter adapter = new();
        List<RequestResultKind> outcomes = [];
        adapter.Track(Task.FromResult(RequestResult<PacketPong>.Success(new())), () => true, result =>
        {
            outcomes.Add(result.Kind);
            adapter.Disconnect();
        });
        adapter.Track(Task.FromResult(RequestResult<PacketPong>.Success(new())),
            () => true, result => outcomes.Add(result.Kind));
        adapter.Track(new TaskCompletionSource<RequestResult<PacketPong>>().Task,
            () => true, result => outcomes.Add(result.Kind));

        adapter.Update();
        adapter.Update();

        CollectionAssert.AreEqual(new[]
        {
            RequestResultKind.Success, RequestResultKind.ConnectionEnded, RequestResultKind.ConnectionEnded,
        }, outcomes);
    }

    [TestMethod]
    public void Update_ReplacedConnectionDeliversConnectionEnded()
    {
        MainThreadRequestAdapter adapter = new();
        RequestResult<PacketPong> outcome = default;
        adapter.Track(Task.FromResult(RequestResult<PacketPong>.Success(new())),
            () => false, result => outcome = result);

        adapter.Update();

        Assert.AreEqual(RequestResultKind.ConnectionEnded, outcome.Kind);
        Assert.IsFalse(outcome.TryGetResponse(out _));
        Assert.IsNull(outcome.End);
    }

    [TestMethod]
    public void Disconnect_CallbackFailureDoesNotPreventRemainingCleanup()
    {
        MainThreadRequestAdapter adapter = new();
        int calls = 0;
        InvalidOperationException failure = new();
        Task<RequestResult<PacketPong>> task = new TaskCompletionSource<RequestResult<PacketPong>>().Task;
        adapter.Track(task, () => true, _ =>
        {
            calls++;
            adapter.Disconnect();
            throw failure;
        });
        adapter.Track(task, () => true, _ => calls++);

        AggregateException exception = Assert.ThrowsExactly<AggregateException>(adapter.Disconnect);

        Assert.AreSame(failure, exception.InnerExceptions.Single());
        adapter.Disconnect();
        Assert.AreEqual(2, calls);
    }
}
