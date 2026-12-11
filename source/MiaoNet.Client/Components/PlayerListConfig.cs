namespace Celeste.Mod.MiaoNet;

public sealed class PlayerListConfig(MiaoNetModuleSettings settings)
{
    public float Scale => settings.PlayerListUIScaleValue;

    public ClipType MapNameClipType => settings.PlayerListMapNameClipType;
}