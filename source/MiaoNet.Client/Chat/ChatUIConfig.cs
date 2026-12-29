namespace Celeste.Mod.MiaoNet;

internal sealed class ChatUIConfig
{
    private readonly MiaoNetModuleSettings settings;

    public float Scale => settings.ChatUIScaleValue;

    public float MessageYPadding => settings.ChatMessagePadding;

    public float BackgroundOpacity => settings.ChatBackgroundOpacityValue;

    public float TextOpacity => settings.ChatTextOpacityValue;

    public float IdleHeight => settings.IdleChatHeightValue;

    public float ActiveHeight => settings.ActiveChatHeightValue;

    public float ShowDuration => settings.ChatDisplayDuration;

    public NewMessageShowingMode NewMessagesShowing => settings.NewMessagesShowing;

    public bool FancyFoldCounter => settings.FancyFoldCounter;

    public double FoldWindowSeconds => settings.FoldWindowSeconds;

    public ChatUIConfig(MiaoNetModuleSettings settings)
    {
        this.settings = settings;
    }
}
