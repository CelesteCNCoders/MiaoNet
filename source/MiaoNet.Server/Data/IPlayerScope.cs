namespace MiaoNet.Server;

public interface IPlayerScope
{
    IEnumerable<ServerPlayer> Players { get; }
}
