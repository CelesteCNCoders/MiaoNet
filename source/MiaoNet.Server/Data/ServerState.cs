using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using MiaoNet.Shared;

namespace MiaoNet.Server;

[DebuggerDisplay("Players count = {players.Count}, Channels count = {channels.Count}")]
public sealed class ServerState : IPlayerScope, IDisposable
{
    internal ReaderWriterLockSlim StateLock { get; } = new();

    internal int TickRate
    {
        get => Volatile.Read(ref field);
        set => Volatile.Write(ref field, value);
    }

    internal const int DefaultCrossRoomTickRate = 10;

    internal int CrossRoomTickRate
    {
        get => Volatile.Read(ref field);
        set
        {
            Volatile.Write(ref field, value);
            CrossRoomTickRateChanged?.Invoke();
        }
    }

    // The timer and the wire format both use whole milliseconds.
    internal ushort SampleMilliseconds => (ushort)Math.Round(1000d / CrossRoomTickRate, MidpointRounding.AwayFromZero);

    internal event Action? CrossRoomTickRateChanged;

    private int nextPlayerID;
    private int nextChannelID;

    private ImmutableDictionary<int, ServerPlayer> players;
    private ImmutableDictionary<int, ServerChannel> channels;

    public ImmutableDictionary<int, ServerPlayer> Players => players;

    IEnumerable<ServerPlayer> IPlayerScope.Players => players.Values;

    public ImmutableDictionary<int, ServerChannel> Channels => channels;

    public ServerState(int tickRate = PacketTickRate.Default, int crossRoomTickRate = DefaultCrossRoomTickRate)
    {
        if (!PacketTickRate.IsValid(tickRate))
            throw new ArgumentOutOfRangeException(nameof(tickRate), tickRate, "Frame rate must be between 1 and 60 Hz.");
        if (!PacketTickRate.IsValid(crossRoomTickRate))
            throw new ArgumentOutOfRangeException(nameof(crossRoomTickRate), crossRoomTickRate, "Cross-room tick rate must be between 1 and 60 Hz.");

        TickRate = tickRate;
        CrossRoomTickRate = crossRoomTickRate;
        nextPlayerID = nextChannelID = 0;

        players = ImmutableDictionary<int, ServerPlayer>.Empty;
        channels = ImmutableDictionary<int, ServerChannel>.Empty
            .Add(
                ChannelInfo.MainChannelID,
                new ServerChannel(ChannelInfo.MainChannelID, new ChannelInfo("main"))
            );
    }

    internal ServerChannel MainChannel => channels[ChannelInfo.MainChannelID];

    internal int AllocatePlayerID() 
        => Interlocked.Increment(ref nextPlayerID);

    public void Dispose() 
        => StateLock.Dispose();

    public ServerChannel CreateNewChannel(ChannelInfo channelInfo)
    {
        int id = Interlocked.Increment(ref nextChannelID);
        ServerChannel channel = new(id, channelInfo);
        return channel;
    }

    public bool TryGetChannelByName(string name, [NotNullWhen(true)] out ServerChannel? channel)
    {
        foreach (var c in channels.Values)
        {
            if (c.Info.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                channel = c;
                return true;
            }
        }
        channel = null;
        return false;
    }

    public void AddPlayer(ServerPlayer player)
    {
        ServerMap? map = player.Channel.GetMap(player.Location.Map);
        using (new ServerMapWriteLockScope(map))
            AddPlayerCore(player);
    }

    private void AddPlayerCore(ServerPlayer player)
    {
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Add(c.ID, c), player);
        Debug.Assert(result);
        player.Channel.OnAddPlayer(player);
    }

    public void AddChannel(ServerChannel channel)
    {
        bool result = ImmutableInterlocked.Update(ref channels, (d, c) => d.Add(c.ID, c), channel);
        Debug.Assert(result);
    }

    public void RemovePlayer(ServerPlayer player)
    {
        ServerMap? map = player.Channel.GetMap(player.Location.Map);
        using (new ServerMapWriteLockScope(map))
            RemovePlayerCore(player);
    }

    private void RemovePlayerCore(ServerPlayer player)
    {
        bool result = ImmutableInterlocked.Update(ref players, (d, c) => d.Remove(c.ID), player);
        Debug.Assert(result);
        player.Channel.OnRemovePlayer(player);
        TryRemoveEmptyChannel(player.Channel);
    }

    public void PlayerChannelMove(ServerPlayer player, ServerChannel from, ServerChannel to)
    {
        ServerMap? fromMap = from.GetMap(player.Location.Map);
        ServerMap? toMap = to.GetMap(player.Location.Map);
        using (new ServerMapWriteLockScope(fromMap, toMap))
            PlayerChannelMoveCore(player, from, to);
    }

    internal void PlayerChannelMoveCore(ServerPlayer player, ServerChannel from, ServerChannel to)
    {
        Debug.Assert(channels.ContainsValue(from));
        Debug.Assert(channels.ContainsValue(to));

        from.OnRemovePlayer(player);
        player.Channel = to;
        to.OnAddPlayer(player);
        TryRemoveEmptyChannel(from);
    }

    /// <summary>
    /// Removes the channel if it is empty and not the always-retained main channel.
    /// Does nothing otherwise.
    /// </summary>
    private void TryRemoveEmptyChannel(ServerChannel channel)
    {
        if (channel.Players.Count == 0 && channel.ID != ChannelInfo.MainChannelID)
        {
            bool result = ImmutableInterlocked.Update(ref channels, (d, c) => d.Remove(c.ID), channel);
            Debug.Assert(result);
        }
    }
}
