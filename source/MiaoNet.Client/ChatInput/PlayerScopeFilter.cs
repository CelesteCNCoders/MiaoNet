namespace Celeste.Mod.MiaoNet;

internal enum PlayerScopeFilter : byte
{
    Any,
    SameChannel,
    SameChannelOrSelf,
    SameMap
}

internal static class PlayerScopeFilterExtensions
{
    public static PlayerScopeFilter ToPlayerScopeFilter(this CommandSegmentType segmentType)
        => segmentType switch
        {
            CommandSegmentType.Player => PlayerScopeFilter.Any,
            CommandSegmentType.PlayerSameChannel => PlayerScopeFilter.SameChannel,
            CommandSegmentType.PlayerSameChannelOrSelf => PlayerScopeFilter.SameChannelOrSelf,
            CommandSegmentType.PlayerSameMap => PlayerScopeFilter.SameMap,
            _ => throw new ArgumentOutOfRangeException(
                nameof(segmentType), segmentType, "Not a player segment type.")
        };
}
