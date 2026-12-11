using System.Globalization;
using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.ChatInputBox;

public sealed class ChatMessageListView
{
    private record struct ChatMessageViewState(float ShowTimer, float FadeOut = 1f, float CounterPopTimer = 0f);
    private readonly Dictionary<ChatItem, ChatMessageViewState> viewStates = new();


    private ChatMessageManager chatMessageManager;
    private readonly ITextRenderer textRenderer;
    private readonly ChatUIConfig config;

    private bool active;

    private float lastMouseScrollWheelValue;
    private float targetScroll;
    private float scroll;

    private List<ChatItem> chatLog => active || NewMessagesShowing == NewMessageShowingMode.WithTab
        ? chatMessageManager.ActiveChatLog
        : NewMessagesShowing == NewMessageShowingMode.ShowAll
            ? chatMessageManager.GlobalChatLog
            : [];
    private List<ChatItem> fullChatLog => chatMessageManager.AllChatLog;


    public float BackgroundOpacity { get; set; } = 0.5f;

    public float TextOpacity { get; set; } = 1f;

    public float IdleHeight { get; set; } = 0.2f;

    public float ActiveHeight { get; set; } = 0.8f;

    public float ShowDuration { get; set; } = 8f;

    public NewMessageShowingMode NewMessagesShowing { get; set; } = NewMessageShowingMode.ShowAll;

    public bool FancyFoldCounter { get; set; } = true;

    // drives the rainbow color of the fold counter
    private float counterAnimClock;

    public float MessageYPadding { get; set; } = 8f;

    private ChatMessageViewState getOrInitViewState(ChatItem key)
    {
        if (!viewStates.TryGetValue(key, out var viewState))
        {
            // a freshly folded line appears with its counter pop animation playing
            viewState = key.RepeatCount > 1
                ? new(ShowDuration, CounterPopTimer: FoldCounter.PopDuration)
                : new(ShowDuration);
        }
        return viewState;
    }


    public ChatMessageListView(ChatMessageManager chatMessageManager, ITextRenderer textRenderer, ChatUIConfig config)
    {
        this.chatMessageManager = chatMessageManager;
        this.textRenderer = textRenderer;
        this.config = config;
    }

    private float ClampScrollValue(float value)
    {
        // can we avoid recalculating these?
        const float Margin = 16f;
        const float Padding = 8f;
        const float MessageYPadding = 8f;

        float lineHeight = textRenderer.LineHeight * config.Scale;
        float messageLineHeight = (lineHeight + 2 * MessageYPadding);
        float totalMessagesHeight = chatLog.Count * messageLineHeight;

        float baseY = Engine.Height - Margin - lineHeight * 1.5f - Padding;
        float maxHeightV = (active ? ActiveHeight : IdleHeight) * baseY;
        maxHeightV = (int)(maxHeightV / messageLineHeight) * messageLineHeight;

        return Math.Clamp(value, 0f, Math.Max(totalMessagesHeight - maxHeightV, 0f));
    }

    public void Activate()
    {
        active = true;
    }

    public void Deactivate()
    {
        active = false;
        targetScroll = 0f;
        scroll = 0f;
    }

    public void Update()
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

        targetScroll += scrollDelta;
        targetScroll = ClampScrollValue(targetScroll);
        float maxMove = Math.Max(Math.Abs(targetScroll - scroll), 8f) * 8f * Engine.RawDeltaTime;
        scroll = Calc.Approach(scroll, targetScroll, maxMove);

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

    public void Render()
    {
        // if (showingChatLog.Count == 0)
        //     return;

        const float Margin = 16f;
        const float Padding = 8f;

        float scale = config.Scale;
        float lineHeight = textRenderer.LineHeight * scale;
        float inputBoxTopY = Engine.Height - Margin - lineHeight - Padding * 2f;
        float tabViewTopY = inputBoxTopY - lineHeight - Padding * 2f;
        float messageLineHeight = lineHeight + 2 * MessageYPadding;

        float baseY = active ? tabViewTopY : inputBoxTopY;
        Vector2 baseLoc = new Vector2(Margin, baseY);

        float curY = baseLoc.Y;
        int firstVisibleMessageIndex = chatLog.Count - 1;

        if (active)
        {
            curY += scroll;

            for (int i = chatLog.Count - 1; i >= 0; i--)
            {
                if (curY > baseLoc.Y)
                {
                    curY -= messageLineHeight;
                    continue;
                }
                firstVisibleMessageIndex = i;
                break;
            }
        }

        if (firstVisibleMessageIndex + 1 < chatLog.Count)
        {
            float pCurY = curY + messageLineHeight;
            float alpha = 1f - (pCurY - baseLoc.Y) / messageLineHeight;
            DrawSingleMessage(chatLog[firstVisibleMessageIndex + 1], baseLoc.X, pCurY, alpha, scale);
        }

        float maxHeightV = (active ? ActiveHeight : IdleHeight) * baseY;
        maxHeightV = (int)(maxHeightV / messageLineHeight) * messageLineHeight;
        int nextInvisibleMessageIndex = -1;
        for (int i = firstVisibleMessageIndex; i >= 0; i--)
        {
            if (curY < baseLoc.Y - maxHeightV)
            {
                nextInvisibleMessageIndex = i;
                break;
            }

            if (!DrawSingleMessage(chatLog[i], baseLoc.X, curY, 1f, scale))
                break;

            curY -= messageLineHeight;
        }
        if (nextInvisibleMessageIndex > 0)
        {
            float alpha = 1f - (baseLoc.Y - maxHeightV - curY) / messageLineHeight;
            DrawSingleMessage(chatLog[nextInvisibleMessageIndex], baseLoc.X, curY, alpha, scale);
        }
    }

    private bool DrawSingleMessage(ChatItem chatItem, float x, float curY, float alpha, float scale)
    {
        var state = getOrInitViewState(chatItem);
        float fade = state.FadeOut;
        if (active)
            fade = 1f;
        else if (fade == 0f)
            return false;
        fade *= alpha;
        chatItem.render(x, curY, fade, BackgroundOpacity, TextOpacity, MessageYPadding, textRenderer, config,
            FancyFoldCounter, counterAnimClock,
            1f - state.CounterPopTimer / FoldCounter.PopDuration);
        return true;

    }

    public void CleanUp()
    {
        viewStates.Clear();
    }
}
