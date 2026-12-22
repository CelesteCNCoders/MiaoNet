using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatMessageListView
{
    private record struct ChatMessageViewState(float ShowTimer, float FadeOut = 1f, float CounterPopTimer = 0f);
    private readonly Dictionary<ChatItem, ChatMessageViewState> viewStates = new();
    private readonly ChatMessageManager chatMessageManager;
    private readonly ChatUIConfig config;

    private float lastMouseScrollWheelValue;
    private readonly ChatScroll<ChatItem> scroll;
    private float pendingScroll;
    private (float Height, float Width, float Scale, float Padding)? scrollMetrics;

    public bool IsAtBottom => scroll.IsAtBottom;

    public ChatMessageListView(ChatMessageManager chatMessageManager, ChatUIConfig config)
    {
        this.chatMessageManager = chatMessageManager;
        this.config = config;
        scroll = new(item => item.GetHeight(config));
        chatMessageManager.ViewReset += ResetScroll;
        chatMessageManager.MessageRemoving += item =>
        {
            if (!IsAtBottom)
            {
                scroll.Remove(chatMessageManager.ActiveChatLog.LastIndexOf(item));
                scrollMetrics = null;
            }
        };
    }

    private IReadOnlyList<ChatItem> GetChatLog(bool active)
        => active ? chatMessageManager.ActiveChatLog : config.NewMessagesShowing switch
        {
            NewMessageShowingMode.WithTab => chatMessageManager.ActiveChatLog,
            NewMessageShowingMode.HideAll => [],
            _ => chatMessageManager.GlobalChatLog
        };

    // drives the rainbow color of the fold counter
    private float counterAnimClock;

    private ChatMessageViewState getOrInitViewState(ChatItem key)
    {
        if (!viewStates.TryGetValue(key, out var viewState))
        {
            // a freshly folded line appears with its counter pop animation playing
            viewState = key.RepeatCount > 1
                ? new(config.ShowDuration, CounterPopTimer: FoldCounter.PopDuration)
                : new(config.ShowDuration);
        }
        return viewState;
    }

    public void ResetScroll()
    {
        pendingScroll = 0f;
        scroll.Reset();
    }

    public void Update(bool active)
    {
        counterAnimClock += Engine.RawDeltaTime;

        // this seems a fna bug...
        // we need to manually call `MouseState.Get()`
        float currentScrollWheelValue = Mouse.GetState().ScrollWheelValue;
        float scrollDelta = currentScrollWheelValue - lastMouseScrollWheelValue;
        lastMouseScrollWheelValue = currentScrollWheelValue;

        const float KeyboardScrollSpeed = 1024f;
        if (MInput.Keyboard.Check(Keys.PageUp))
            scrollDelta += KeyboardScrollSpeed * Engine.RawDeltaTime;
        else if (MInput.Keyboard.Check(Keys.PageDown))
            scrollDelta -= KeyboardScrollSpeed * Engine.RawDeltaTime;

        if (active)
        {
            pendingScroll += scrollDelta;
            var layout = config.GetLayout(active);
            var metrics = (layout.MessageHeight, config.MessageWidth, layout.Scale, config.MessageYPadding);
            if (pendingScroll != 0f || scrollMetrics != metrics)
            {
                float maxMove = Math.Max(Math.Abs(pendingScroll), 8f) * 8f * Engine.RawDeltaTime;
                float step = Math.Clamp(pendingScroll, -maxMove, maxMove);
                pendingScroll = scroll.Move(chatMessageManager.ActiveChatLog, step, layout.MessageHeight)
                    ? pendingScroll - step : 0f;
                scrollMetrics = metrics;
            }
        }

        var fullChatLog = chatMessageManager.AllChatLog;
        for (int i = fullChatLog.Count - 1; i >= 0; i--)
        {
            var item = fullChatLog[i];
            var state = getOrInitViewState(item);
            if (state.CounterPopTimer > 0f)
                state.CounterPopTimer -= Engine.RawDeltaTime;
            if (state.ShowTimer > 0f)
            {
                // NoNewMessage now renders an empty list so no need to manually fade message out anymore.
                state.ShowTimer -= Engine.RawDeltaTime;
            }
            else
            {
                if (state.FadeOut > 0f)
                {
                    const float DisappearDuration = 0.25f;
                    state.FadeOut -= (1f / DisappearDuration) * Engine.RawDeltaTime;
                    if (state.FadeOut < 0f)
                        state.FadeOut = 0f;
                }
                else
                {
                    break;
                }
            }
            viewStates[item] = state;
        }

        // folding replaces the old ChatItem, so sweep its stale view state instead
        // of letting replaced items pile up until the next CleanUp
        if (viewStates.Count > fullChatLog.Count)
        {
            foreach (var stale in viewStates.Keys.Where(k => !fullChatLog.Contains(k)).ToArray())
                viewStates.Remove(stale);
        }
    }

    public void Render(bool active, ChatUILayout layout)
    {
        var chatLog = GetChatLog(active);
        if (chatLog.Count == 0 || (!active && getOrInitViewState(chatLog[^1]).FadeOut == 0f))
            return;

        float bottom = layout.MessageBottom + scroll.Offset;
        float clipTop = active ? layout.MessageTop : layout.IdleClipTop(chatLog[^1].GetHeight(config), config.MessageYPadding);
        using var clip = new MiaoNetContext.VerticalClip(clipTop, layout.MessageBottom);
        for (int i = scroll.BottomIndex(chatLog.Count); i >= 0 && bottom > layout.MessageTop; i--)
        {
            var item = chatLog[i];
            var state = getOrInitViewState(item);
            if (!active && state.FadeOut == 0f)
                break;
            float height = item.GetHeight(config);
            if (!active && i != chatLog.Count - 1 && !layout.FitsIdleMessage(bottom, height))
                break;
            item.Render(ChatUILayout.Margin, bottom, height, active ? 1f : state.FadeOut, config, counterAnimClock,
                1f - state.CounterPopTimer / FoldCounter.PopDuration);
            bottom -= height;
        }
    }

    public void CleanUp()
    {
        viewStates.Clear();
    }
}
