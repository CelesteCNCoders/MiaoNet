namespace Celeste.Mod.MiaoNet;

/// <summary>
/// Used to specify parts of command args
/// </summary>
public enum CommandSegmentType : byte
{
    Text,
    Emote,
    Player,
    PlayerSameChannel,
    PlayerSameChannelOrSelf,
    PlayerSameMap,
    Channel,
    ChatChannelType,
    CommandName,
    HereScope
}
