using MiaoNet.Server;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerConnectionLifecycleTests
{
    [TestMethod]
    public async Task ProcessingStopsBeforeRemovalAndTransportEndsBeforeReservationRelease()
    {
        AuthIDReservationRegistry registry = new();
        Assert.IsTrue(registry.TryReserve(1));
        List<string> events = new();
        TaskCompletionSource processing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource transport = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ServerConnectionLifecycle lifecycle = new(
            () => { events.Add("remove"); events.Add("left"); },
            () => { events.Add("release"); registry.Release(1); }
        );
        lifecycle.MarkRegistered();

        Task run = lifecycle.RunAsync(new(processing.Task, transport.Task));
        Assert.IsEmpty(events);
        processing.SetResult();
        await SpinWaitAsync(() => events.Contains("left"));

        Assert.IsFalse(run.IsCompleted);
        Assert.IsFalse(registry.TryReserve(1));
        transport.SetResult();
        await run;
        lifecycle.Finish();
        Assert.IsTrue(registry.TryReserve(1));

        lifecycle.Finish();
        Assert.IsFalse(registry.TryReserve(1));
        CollectionAssert.AreEqual(new[] { "remove", "left", "release" }, events);
    }

    [TestMethod]
    public async Task RemovalFailureIsNotRetriedAndKeepsReservation()
    {
        List<string> events = new();
        ServerConnectionLifecycle lifecycle = new(
            () => { events.Add("remove"); throw new InvalidOperationException("remove"); },
            () => events.Add("release")
        );
        lifecycle.MarkRegistered();

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => lifecycle.RunAsync(new(Task.CompletedTask, Task.CompletedTask))
        );
        lifecycle.Finish();

        CollectionAssert.AreEqual(new[] { "remove" }, events);
    }

    [TestMethod]
    public async Task UnregisterFailureStillWaitsForTransportAndKeepsReservation()
    {
        List<string> events = new();
        TaskCompletionSource transport = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ServerConnectionLifecycle lifecycle = new(
            () => { events.Add("remove"); events.Add("left"); throw new InvalidOperationException("notify"); },
            () => events.Add("release")
        );
        lifecycle.MarkRegistered();

        Task run = lifecycle.RunAsync(new(Task.CompletedTask, transport.Task));
        Assert.IsFalse(run.IsCompleted);
        transport.SetResult();
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => run);
        lifecycle.Finish();

        CollectionAssert.AreEqual(new[] { "remove", "left" }, events);
    }

    [TestMethod]
    public async Task ProcessingFailureStillRemovesAndAwaitsTransport()
    {
        List<string> events = new();
        TaskCompletionSource transport = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ServerConnectionLifecycle lifecycle = CreateLifecycle(events);
        lifecycle.MarkRegistered();

        Task run = lifecycle.RunAsync(new(Task.FromException(new IOException()), transport.Task));
        Assert.IsFalse(run.IsCompleted);
        transport.SetResult();
        await Assert.ThrowsExactlyAsync<IOException>(() => run);
        lifecycle.Finish();

        CollectionAssert.AreEqual(new[] { "remove", "left", "release" }, events);
    }

    [TestMethod]
    public void InitializationFailureAfterRegistrationRemovesAndReleases()
    {
        List<string> events = new();
        ServerConnectionLifecycle lifecycle = CreateLifecycle(events);
        lifecycle.MarkRegistered();

        lifecycle.Finish();

        CollectionAssert.AreEqual(new[] { "remove", "left", "release" }, events);
    }

    [TestMethod]
    public void UnregisteredConnectionReleasesReservationWithoutRemoval()
    {
        List<string> events = new();
        ServerConnectionLifecycle lifecycle = CreateLifecycle(events);

        lifecycle.Finish();

        CollectionAssert.AreEqual(new[] { "release" }, events);
    }

    private static ServerConnectionLifecycle CreateLifecycle(List<string> events)
        => new(
            () => { events.Add("remove"); events.Add("left"); },
            () => events.Add("release")
        );

    private static async Task SpinWaitAsync(Func<bool> predicate)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(2));
        while (!predicate())
            await Task.Delay(1, timeout.Token);
    }
}
