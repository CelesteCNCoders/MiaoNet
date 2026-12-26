using System.Collections.Immutable;

namespace MiaoNet.Server;

public sealed record ServerStatusSnapshot(int PlayersCount, int TickRate, int CrossRoomTickRate, ImmutableArray<ServerStatusSnapshot.Channel> Channels)
{
    public sealed record Channel(int ID, string Name, bool IsPrivate, ImmutableArray<Player> Players);

    public sealed record Player(int ID, string Name, string Location);
}
