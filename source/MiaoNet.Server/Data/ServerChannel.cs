using System.Collections.Immutable;
using System.Diagnostics;
using MiaoNet.Shared;

namespace MiaoNet.Server;

public sealed class ServerChannel : IPlayerScope
{
    private ImmutableHashSet<ServerPlayer> players;
    private ImmutableDictionary<PlayerMapLocation, ServerMap> maps;

    public int ID { get; }

    public ChannelInfo Info { get; }

    public bool IsPrivate => Info.IsPrivate;

    public ImmutableHashSet<ServerPlayer> Players => players;

    IEnumerable<ServerPlayer> IPlayerScope.Players => players;

    public ImmutableDictionary<PlayerMapLocation, ServerMap> Maps => maps;

    public ServerChannel(int id, ChannelInfo info)
    {
        ID = id;
        Info = info;
        players = ImmutableHashSet<ServerPlayer>.Empty;
        maps = ImmutableDictionary<PlayerMapLocation, ServerMap>.Empty;
    }

    internal void OnAddPlayer(ServerPlayer player)
    {
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Add(c), player);
        Debug.Assert(result);

        var map = player.Location.Map;
        OnPlayerMapMoveTo(player, map);
    }

    internal void OnPlayerMapMove(ServerPlayer player, PlayerMapLocation from, PlayerMapLocation to)
    {
        OnPlayerMapMoveFrom(player, from);
        OnPlayerMapMoveTo(player, to);
    }

    private void OnPlayerMapMoveFrom(ServerPlayer player, PlayerMapLocation from)
    {
        if (from.IsEmpty)
            return;

        var oldMap = maps[from];
        oldMap.OnRemovePlayer(player);
        if (oldMap.Players.IsEmpty)
        {
            bool result = ImmutableInterlocked.Update(ref maps, (d, u) => d.Remove(u.MapLocation), oldMap);
            Debug.Assert(result);
        }
    }

    private void OnPlayerMapMoveTo(ServerPlayer player, PlayerMapLocation to)
    {
        if (to.IsEmpty)
            return;

        if (maps.TryGetValue(to, out var map))
        {
            map.OnAddPlayer(player);
        }
        else
        {
            ServerMap mapNew = new(to, player);
            bool result = ImmutableInterlocked.Update(
                ref maps,
                (d, m) => d.Add(m.MapLocation, m),
                mapNew
            );
            Debug.Assert(result);
        }
    }

    internal void OnRemovePlayer(ServerPlayer player)
    {
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Remove(c), player);
        Debug.Assert(result);

        var map = player.Location.Map;
        OnPlayerMapMoveFrom(player, map);
    }

    internal ServerMap? GetMap(PlayerMapLocation mapLocation)
        => mapLocation.IsEmpty ? null : maps.GetValueOrDefault(mapLocation);
}
