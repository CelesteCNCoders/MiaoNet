namespace Celeste.Mod.MiaoNet;

internal enum PlayerScopeFilter : byte
{
    Any,
    SameChannel,
    SameMap
}

internal static class PlayerScopeFilterExtensions
{
    public static PlayerScopeFilter ToPlayerScopeFilter(this CommandSegmentType segmentType)
        => segmentType switch
        {
            CommandSegmentType.Player => PlayerScopeFilter.Any,
            CommandSegmentType.PlayerSameChannel => PlayerScopeFilter.SameChannel,
            CommandSegmentType.PlayerSameMap => PlayerScopeFilter.SameMap,
            _ => throw new ArgumentOutOfRangeException(
                nameof(segmentType), segmentType, "Not a player segment type.")
        };
}
