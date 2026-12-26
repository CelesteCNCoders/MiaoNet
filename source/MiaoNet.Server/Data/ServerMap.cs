using System.Collections.Immutable;
using System.Diagnostics;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public sealed class ServerMap : IPlayerScope
{
    private ImmutableHashSet<ServerPlayer> players;

    /// <summary>
    /// Protects this map's membership and the mutable frame state of its players.
    /// Frame updates take a read lock; membership changes, baseline snapshots and
    /// relocation transactions take a write lock.
    /// </summary>
    internal ReaderWriterLockSlim StateLock { get; }

    internal long ViewRevision { get; private set; }

    public PlayerMapLocation MapLocation { get; }

    public ImmutableHashSet<ServerPlayer> Players => players;

    IEnumerable<ServerPlayer> IPlayerScope.Players => players;

    public ServerMap(PlayerMapLocation mapLocation, ServerPlayer player)
    {
        players = ImmutableHashSet<ServerPlayer>.Empty.Add(player);
        BeginView(player);
        MapLocation = mapLocation;
        StateLock = new();
    }

    internal void BeginView(ServerPlayer player)
        => player.ViewRevision = ++ViewRevision;

    internal void OnAddPlayer(ServerPlayer player)
    {
        Debug.Assert(StateLock.IsWriteLockHeld);

        BeginView(player);
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Add(c), player);
        Debug.Assert(result);
    }

    internal void OnRemovePlayer(ServerPlayer player)
    {
        Debug.Assert(StateLock.IsWriteLockHeld);

        player.Frames.EndWindow(0);
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Remove(c), player);
        Debug.Assert(result);
    }

    public IReadOnlyCollection<PlayerMovedInitialDataWithID> GetPlayerMovedInitialDatas(ServerPlayer except)
    {
        Debug.Assert(StateLock.IsWriteLockHeld);

        var list = new List<PlayerMovedInitialDataWithID>(players.Count);
        foreach (var player in players)
        {
            // players that in debug map can cause null state
            if (player == except || player.State is null)
                continue;
            list.Add(new PlayerMovedInitialDataWithID(player.ID, new PlayerMovedInitialData(player.State.Clone())));
        }
        return list;
    }
}
