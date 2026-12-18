using MiaoNet.Shared;

namespace MiaoNet.Server;

public static class PlayerSyncExtensions
{
    public static bool ShouldSyncFrom(this ServerPlayer player, ServerPlayer other)
        => PlayerSyncPolicy.ShouldSyncFrom(player.Channel == other.Channel, player.Location, other.Location);
}
