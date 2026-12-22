namespace Celeste.Mod.MiaoNet;

internal sealed class ChatUIConfig
{
    public const float MaxMessageWidth = 640f;
    public const float AutoWrapThreshold = 0.9f;

    private readonly MiaoNetModuleSettings settings;

    public float Scale => settings.ChatUIScaleValue;

    public float MessageYPadding => settings.ChatMessagePadding;

    public float BackgroundOpacity => settings.ChatBackgroundOpacityValue;

    public float TextOpacity => settings.ChatTextOpacityValue;

    public ChatUILayout GetLayout(bool active)
        => new(Engine.Height, Scale, MiaoNetFont.ENZhsLineHeight, active,
            active ? settings.ActiveChatHeightValue : settings.IdleChatHeightValue);

    public float ShowDuration => settings.ChatDisplayDuration;

    public NewMessageShowingMode NewMessagesShowing => settings.NewMessagesShowing;

    public bool FancyFoldCounter => settings.FancyFoldCounter;

    public double FoldWindowSeconds => settings.FoldWindowSeconds;

    public ChatUIConfig(MiaoNetModuleSettings settings)
    {
        this.settings = settings;
    }
}
