namespace MiaoNet.Shared;

/// <summary>
/// Pure-data visibility rule shared by the client and server player adapters:
/// a player can see another player only in the same channel, when the viewer is
/// placed in a map and the other player is not in a debug map, and both are on
/// the same map.
/// </summary>
public static class PlayerSyncPolicy
{
    public static bool ShouldSyncFrom(bool sameChannel, PlayerLocation viewerLocation, PlayerLocation otherLocation)
    {
        if (!sameChannel)
            return false;

        if (viewerLocation.IsEmpty)
            return false;

        if (otherLocation.IsInDebugMap)
            return false;

        if (viewerLocation.Map != otherLocation.Map)
            return false;

        return true;
    }
}
