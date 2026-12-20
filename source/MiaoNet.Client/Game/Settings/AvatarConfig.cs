namespace Celeste.Mod.MiaoNet;

public readonly struct AvatarConfig
{
    public bool ShowAvatar { get; }

    public AvatarShape Shape { get; }

    public AvatarConfig(bool showAvatar, AvatarShape shape)
    {
        ShowAvatar = showAvatar;
        Shape = shape;
    }
}
