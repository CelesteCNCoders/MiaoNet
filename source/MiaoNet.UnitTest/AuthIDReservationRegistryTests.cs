using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MiaoNet.Server.Tests;

[TestClass]
public sealed class AuthIDReservationRegistryTests
{
    [TestMethod]
    public void TryReserve_RejectsDuplicateAuthIDUntilReservationIsReleased()
    {
        AuthIDReservationRegistry registry = new();

        Assert.IsTrue(registry.TryReserve(42));
        Assert.IsFalse(registry.TryReserve(42));

        registry.Release(42);

        Assert.IsTrue(registry.TryReserve(42));
    }

    [TestMethod]
    public async Task TryReserve_AllowsOnlyOneConcurrentReservationForAnAuthID()
    {
        AuthIDReservationRegistry registry = new();
        using Barrier barrier = new(16);

        Task<bool>[] attempts = Enumerable.Range(0, 16)
            .Select(_ => Task.Run(() =>
            {
                barrier.SignalAndWait();
                return registry.TryReserve(42);
            }))
            .ToArray();

        bool[] results = await Task.WhenAll(attempts);

        Assert.AreEqual(1, results.Count(result => result));
    }
}
