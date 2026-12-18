namespace MiaoNet.Server;

public interface IServerAdministration
{
    int OnlinePlayersCount { get; }

    bool KickPlayer(int playerID, string reason);

    void KickByAuthID(int authID, string reason);

    ServerStatusSnapshot GetStatusSnapshot();

    bool TrySetTickRate(int tickRate);

    void Announce(string message);
}
