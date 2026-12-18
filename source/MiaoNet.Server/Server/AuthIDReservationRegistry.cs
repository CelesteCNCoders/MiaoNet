namespace MiaoNet.Server;

internal sealed class AuthIDReservationRegistry
{
    private readonly Lock reservationLock = new();
    private readonly HashSet<int> reservedAuthIDs = [];

    public bool TryReserve(int authId)
    {
        lock (reservationLock)
            return reservedAuthIDs.Add(authId);
    }

    public void Release(int authId)
    {
        lock (reservationLock)
            reservedAuthIDs.Remove(authId);
    }
}
