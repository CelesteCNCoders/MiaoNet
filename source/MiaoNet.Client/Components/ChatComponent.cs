using MiaoNet.Shared;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

#pragma warning disable CA1305

public sealed partial class ChatComponent : MiaoNetComponent
{
    // from CelesteNet
    private sealed class PauseUpdateOverlay : Overlay
    {
        public override void Update()
        {
            base.Update();

            foreach (Entity e in Engine.Scene[Tags.PauseUpdate])
                if (e.Active && e is not TextMenu)
                    e.Update();
        }
    }

    // I hate these "previous" things
    private bool previousCommandsEnabled = false;
    private bool previousScenePaused = false;
    private bool previousAllowHudHide = true;
    private readonly PauseUpdateOverlay dummyOverlay;

    private bool active;
    private float backdropFade;
    private readonly ChatInputBox inputBox;
    private readonly ChatMessageManager messages = new();
    private readonly ChatMessageListView messageList;
    private readonly ChatTabListView tabs;

    private readonly CommandParser cmdParser;

    private readonly ChatMessageFactory chatMessageFactory;

    private string lastInput = string.Empty;
    private readonly List<string> inputHistory;
    private int historyIndex;
    private readonly ChatSendTarget sendTarget = new();

    public bool Active => active;

    public float BackdropFade => backdropFade;

    public bool NeedsBackdropBlur => active || backdropFade > 0f || messageList.HasVisibleMessages(active);

    public ChatComponent(MiaoNetContext context)
        : base(context)
    {
        inputHistory = new();
        dummyOverlay = new();
        cmdParser = new(MiaoNetCommand.Commands);
        chatMessageFactory = new(context);
        inputBox = new(new ChatCompletionProvider(context, cmdParser));
        inputBox.EmptyTabPressed += sendTarget.Cycle;
        messageList = new(messages);
        tabs = new(messages);
        ResetChat();

        context.ClientInitialized += Context_ClientInitialized;
        context.ChatMessageReceived += Context_ChatMessageReceived;
        context.PlayerJoined += Context_PlayerJoined;
        context.PlayerLeft += Context_PlayerLeft;
        context.SelfChannelMoveFailed += Context_SelfChannelMoveFailed;
    }

    private void Context_PlayerJoined(OnlinePlayer player)
    {
        if (!MiaoNetModule.Settings.PlayerPresenceMessages)
            return;
        string text = PFormat.Format(context.PlayerPresenceMessage.PlayerJoined, player.GetDisplayName(false, context.ShowAvatar));
        AddLocalChat(MiaoNetChatText.CreateAnnouncement(text));
    }

    private void Context_PlayerLeft(OnlinePlayer player)
    {
        if (!MiaoNetModule.Settings.PlayerPresenceMessages)
            return;
        string text = PFormat.Format(context.PlayerPresenceMessage.PlayerLeft, player.GetDisplayName(false, context.ShowAvatar));
        AddLocalChat(MiaoNetChatText.CreateAnnouncement(text));
    }

    private void Context_SelfChannelMoveFailed(PacketPlayerChannelMoveFailed packet)
    {
        string message = packet.Reason switch
        {
            PacketPlayerChannelMoveFailed.FailedReason.InvalidChannelName =>
                PFormat.Format(Dialog.Get("miaonet_commands_channel_invalid_channel_name"), packet.TargetChannelName),
            _ => ConnectionStatus.InternalServerError,
        };
        AddLocalChat(MiaoNetChatText.CreateCommandError(message));
    }

    private void Context_ChatMessageReceived(OnlinePlayer? player, PacketChatMessage packet)
    {
        var settings = MiaoNetModule.Settings;
        if (settings.LiveMode && packet.Type is not ChatMessageType.Server and not ChatMessageType.ServerChat)
            return;

        ReceivedChatMessage received = chatMessageFactory.CreateReceived(player, packet);
        if (received.Text is not null)
        {
            int? channelID = packet.Type == ChatMessageType.Channel ? packet.ChatChannelID : null;

            string? foldKey = null;
            ChatText? foldedText = null;
            if (settings.MessageFolding)
                (foldKey, foldedText) = chatMessageFactory.CreateFoldInfo(packet, received);

            messages.AddChatMessage(packet.DateTime, received.Text, channelID, foldKey, foldedText);
        }
        else
            Logger.Warn(LT.MiaoNet, $"Received a null chat message for type {packet.Type}, content: {packet.Content}.");

        if (received.MentionsSelf)
            Audio.Play(MiaoNetSFX.ChatMention);
    }

    public override void Update()
    {
        var settings = MiaoNetModule.Settings;

        if (!active)
        {
            var btn = settings.ChatButton;
            var btnCmd = settings.ChatCommandButton;
            if (btn.Pressed)
            {
                btn.ConsumePress();
                if (context.IsSuitableToOpenUI)
                    Activate();
            }
            else if (btnCmd.Pressed)
            {
                btnCmd.ConsumePress();
                if (context.IsSuitableToOpenUI)
                {
                    Activate();
                    inputBox.SetText(ChatInputParser.CommandPrefix);
                }
            }
        }
        else
        {
            Engine.Scene.Paused = true;

            if (tabs.FocusedTabIndex is int focusedIndex)
            {
                UpdateTabFocusMode(settings, focusedIndex);
                messageList.Update(active);
                return;
            }
            if (settings.ChatTabFocusButton.Pressed)
            {
                settings.ChatTabFocusButton.ConsumePress();
                int index = messages.ActiveTabIndex;
                SetTabFocus(index < 0 && messages.Channels.Count > 0 ? 0 : index);
                messageList.Update(active);
                return;
            }

            if (MInput.Keyboard.Pressed(Keys.Escape))
            {
                MInputHack.ConsumeAllInputs();
                Deactivate();
                return;
            }
            else if (MInput.Keyboard.Pressed(Keys.Enter))
            {
                MInputHack.ConsumeAllInputs();
                string text = inputBox.Text;
                string trimmedText = text.Trim();
                if (trimmedText != string.Empty)
                {
                    if (inputHistory.Count == 0 || inputHistory[^1] != trimmedText)
                        inputHistory.Add(trimmedText);

                    if (!trimmedText.StartsWith(ChatInputParser.CommandPrefix, StringComparison.Ordinal))
                    {
                        if (!MiaoNetModule.Settings.LiveMode)
                            SendChat(trimmedText);
                        else
                            AddLocalChat(MiaoNetChatText.CreateCommandError(Dialog.Get("miaonet_chat_disabled")));
                    }
                    else
                    {
                        HandleCommand(trimmedText);
                    }
                }

                Deactivate();
                return;
            }

            if (MInput.Keyboard.CurrentState.IsKeyDown(Keys.LeftShift) ||
                MInput.Keyboard.CurrentState.IsKeyDown(Keys.RightShift))
            {
                if (MInput.Keyboard.Pressed(Keys.Left))
                {
                    messages.CycleTabForward();
                    sendTarget.FollowTab(messages.ActiveChannelId);
                }
                else if (MInput.Keyboard.Pressed(Keys.Right))
                {
                    messages.CycleTabBackward();
                    sendTarget.FollowTab(messages.ActiveChannelId);
                }
            }


            if (!inputBox.HasCompletions)
            {
                if (MInput.Keyboard.Pressed(Keys.Up))
                {
                    int i = historyIndex;
                    i -= 1;
                    if (i < 0) i = 0;
                    if (i != historyIndex)
                    {
                        if (historyIndex == inputHistory.Count)
                            lastInput = inputBox.Text;
                        historyIndex = i;
                        inputBox.SetSuppressCompletions();
                        inputBox.SetText(inputHistory[i]);
                    }
                }
                else if (MInput.Keyboard.Pressed(Keys.Down))
                {
                    int i = historyIndex;
                    i += 1;
                    if (i > inputHistory.Count)
                        i = inputHistory.Count;
                    if (i != historyIndex)
                    {
                        historyIndex = i;
                        if (i == inputHistory.Count)
                        {
                            inputBox.SetSuppressCompletions();
                            inputBox.SetText(lastInput);
                        }
                        else
                        {
                            inputBox.SetSuppressCompletions();
                            inputBox.SetText(inputHistory[i]);
                        }
                    }
                }
            }

            inputBox.Update();
        }
        messageList.Update(active);
    }

    public void SetSendChannel(int channelID) => sendTarget.SelectChannel(channelID);

    public void SendChat(string text)
    {
        if (sendTarget.Current is { } channel)
            context.QueuePacket(new PacketSendChatMessage(channel.ID, text));
    }

    public void AddLocalChat(ChatText message)
        => messages.AddLocalChat(message);

    public void OnSentPrivateMessage(DateTime dateTime, OnlinePlayer other, string text)
        => messages.AddChatMessage(dateTime, chatMessageFactory.CreateSentPrivateMessage(other, text), null);

    public void ClearChat()
        => messages.CleanHistory();

    public void HandleCommand(string text)
    {
        var result = cmdParser.Parse(text, out var cmdName, out var cmd, out var args);

        AddLocalChat(MiaoNetChatText.CreateCommandEcho(text));

        if (result != CommandParser.ParseResult.Success)
        {
            TipCommandError(result, cmdName, cmd, args);
            return;
        }

        string? error = cmd!.OnExecute(new MiaoNetCommand.Context(context, args!));
        if (error is not null)
            AddLocalChat(MiaoNetChatText.CreateCommandError(error));

        void TipCommandError(CommandParser.ParseResult result, string cmdName, MiaoNetCommand? cmd, IReadOnlyList<string>? args)
        {
            int argc = args is null ? -1 : args.Count;
            string msg = result switch
            {
                CommandParser.ParseResult.NoSuchCommand =>
                    PFormat.Format(Dialog.Clean("miaonet_command_status_no_such_command"), cmdName),
                CommandParser.ParseResult.MissingArguments =>
                    PFormat.Format(Dialog.Clean("miaonet_command_status_missing_arguments"), cmdName, cmd!.Segments.Count, argc),
                CommandParser.ParseResult.TooManyArguments =>
                    PFormat.Format(Dialog.Clean("miaonet_command_status_too_many_arguments"), cmdName, cmd!.Segments.Count, argc),
            };
            AddLocalChat(MiaoNetChatText.CreateCommandError(msg));
        }
    }

    private void SetTabFocus(int? index)
    {
        tabs.FocusedTabIndex = index;
        inputBox.SetInputPaused(index.HasValue);
    }

    private void UpdateTabFocusMode(MiaoNetModuleSettings settings, int index)
    {
        if (MInput.Keyboard.Pressed(Keys.Escape) || settings.ChatTabFocusButton.Pressed)
        {
            settings.ChatTabFocusButton.ConsumePress();
            MInputHack.ConsumeAllInputs();
            SetTabFocus(null);
            return;
        }

        int last = messages.Channels.Count - 1;
        if (MInput.Keyboard.Pressed(Keys.Left) || Input.MenuLeft.Pressed)
        {
            Input.MenuLeft.ConsumePress();
            SetTabFocus(index == -1 ? last : index - 1);
        }
        else if (MInput.Keyboard.Pressed(Keys.Right) || Input.MenuRight.Pressed)
        {
            Input.MenuRight.ConsumePress();
            SetTabFocus(index == last ? -1 : index + 1);
        }
        else if (Input.MenuConfirm.Pressed)
        {
            Input.MenuConfirm.ConsumePress();
            if (index == -1)
            {
                messages.SelectGlobalTab();
                sendTarget.FollowTab(messages.ActiveChannelId);
                Audio.Play(SFX.ui_main_button_select);
                return;
            }

            var channel = messages.Channels[index];
            bool enabled = !messages.IsChannelEnabledInGlobal(channel.ID);
            SetChannelEnabledInGlobal(channel, enabled);
            Audio.Play(enabled ? SFX.ui_main_button_toggle_on : SFX.ui_main_button_toggle_off);
        }
    }

    private void SetChannelEnabledInGlobal(ChatChannelInfo channel, bool enabled)
    {
        messages.SetChannelEnabledInGlobal(channel.ID, enabled);
        MiaoNetModule.Settings.ChatChannelGlobalFilters[channel.Key] = enabled;
        MiaoNetModule.Instance.SaveSettings();
    }

    private void Context_ClientInitialized(ClientState state)
    {
        ResetChat();
        var filters = MiaoNetModule.Settings.ChatChannelGlobalFilters;
        foreach (var channel in state.ChatChannels)
        {
            bool enabled = filters.GetValueOrDefault(channel.Key, true);
            messages.AddChannel(channel, enabled);
        }
        sendTarget.SetChannels(state.ChatChannels);
    }

    public override void OnDisconnected()
    {
        if (active)
            Deactivate(releaseFocus: false);
        ResetChat();
        inputHistory.Clear();
        historyIndex = 0;
        sendTarget.SetChannels([]);
    }

    private void ResetChat()
    {
        SetTabFocus(null);
        messages.CleanUp();
        messageList.CleanUp();
        tabs.InitialTabTitle = Dialog.Get("miaonet_initial_chat_tab_name");
    }

    private void Activate()
    {
        active = true;
        historyIndex = inputHistory.Count;
        inputBox.Activate();
        previousCommandsEnabled = Engine.Commands.Enabled;
        Engine.Commands.Enabled = false;
        previousScenePaused = Engine.Scene.Paused;
        Engine.Scene.Paused = true;

        if (Engine.Scene is Level level)
        {
            previousAllowHudHide = level.AllowHudHide;
            level.Add(dummyOverlay);
            level.AllowHudHide = false;
        }
        context.HasComponentFocus = true;
    }

    private void Deactivate(bool releaseFocus = true)
    {
        active = false;
        sendTarget.ClearTemporaryTarget();
        inputBox.Deactivate();
        SetTabFocus(null);
        lastInput = string.Empty;
        messageList.ResetScroll();
        Engine.Commands.Enabled = previousCommandsEnabled;
        Engine.Scene.Paused = previousScenePaused;

        if (Engine.Scene is Level level)
        {
            level.CompletelyRemove(dummyOverlay);
            level.AllowHudHide = previousAllowHudHide;
        }
        if (releaseFocus)
            context.HasComponentFocus = false;
    }

    private ChatChannelInfo? GetSendTargetIndicator()
    {
        if (sendTarget.Current is not { } channel)
            return null;

        int? viewedChannelID = messages.ActiveChannelId;
        bool viewingDefault = viewedChannelID is null && channel.ID == sendTarget.Default?.ID;
        if (string.IsNullOrEmpty(channel.Prefix) && (viewingDefault || viewedChannelID == channel.ID))
            return null;

        return channel;
    }

    public void UpdateBackdrop()
        => backdropFade = Calc.Approach(backdropFade, active ? 1f : 0f, 8f * Engine.RawDeltaTime);

    public void RenderBackdrop()
    {
        if (backdropFade <= 0f)
            return;
        Draw.Rect(-1f, -1f, 1922f, 1082f, Color.Black * backdropFade * 0.7f);
    }

    public override void Render()
    {
        float scale = MiaoNetModule.Settings.ChatUIScaleValue;
        messageList.Render(active, scale);
        if (active)
        {
            tabs.Render(scale);
            var indicator = GetSendTargetIndicator();
            inputBox.Render(scale, indicator?.DisplayName, indicator?.Color ?? Color.White);
        }
    }
}
