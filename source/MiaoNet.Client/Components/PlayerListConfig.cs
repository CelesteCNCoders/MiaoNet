namespace Celeste.Mod.MiaoNet;

internal sealed class PlayerListConfig
{
    private readonly MiaoNetModuleSettings settings;

    public float Scale => settings.PlayerListUIScaleValue;

    public ClipType MapNameClipType => settings.PlayerListMapNameClipType;

    public PlayerListConfig(MiaoNetModuleSettings settings)
    {
        this.settings = settings;
    }
}
