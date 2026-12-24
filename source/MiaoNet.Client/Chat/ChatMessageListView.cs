using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatMessageListView(ChatMessageManager chatMessageManager)
{
    private record struct ChatMessageViewState(float ShowTimer, float FadeOut = 1f, float CounterPopTimer = 0f);
    private readonly Dictionary<ChatItem, ChatMessageViewState> viewStates = new();

    private float lastMouseScrollWheelValue;
    private float targetScroll;
    private float scroll;

    private IReadOnlyList<ChatItem> GetChatLog(bool active)
        => active ? chatMessageManager.ActiveChatLog : MiaoNetModule.Settings.NewMessagesShowing switch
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
            int showDuration = MiaoNetModule.Settings.ChatDisplayDuration;
            viewState = key.RepeatCount > 1
                ? new(showDuration, CounterPopTimer: FoldCounter.PopDuration)
                : new(showDuration);
        }
        return viewState;
    }

    private float ClampScrollValue(float value, bool active)
    {
        var settings = MiaoNetModule.Settings;
        // can we avoid recalculating these?
        const float Margin = 16f;
        const float Padding = 8f;
        const float MessageYPadding = 8f;

        float lineHeight = MiaoNetFont.ENZhsLineHeight * settings.ChatUIScaleValue;
        float messageLineHeight = lineHeight + 2 * MessageYPadding;
        float totalMessagesHeight = GetChatLog(active).Count * messageLineHeight;

        float baseY = Engine.Height - Margin - lineHeight * 1.5f - Padding;
        float maxHeightV = (active ? settings.ActiveChatHeightValue : settings.IdleChatHeightValue) * baseY;
        maxHeightV = (int)(maxHeightV / messageLineHeight) * messageLineHeight;

        return Math.Clamp(value, 0f, Math.Max(totalMessagesHeight - maxHeightV, 0f));
    }

    public void ResetScroll()
    {
        targetScroll = 0f;
        scroll = 0f;
    }

    public bool HasVisibleMessages(bool active)
    {
        var chatLog = GetChatLog(active);
        if (chatLog.Count == 0)
            return false;
        if (active)
            return true;

        // rendering walks from the newest message and stops at the first fully faded one
        if (!viewStates.TryGetValue(chatLog[^1], out var state))
            return true;
        return state.ShowTimer > 0f || state.FadeOut > 0f;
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

        targetScroll += scrollDelta;
        targetScroll = ClampScrollValue(targetScroll, active);
        float maxMove = Math.Max(Math.Abs(targetScroll - scroll), 8f) * 8f * Engine.RawDeltaTime;
        scroll = Calc.Approach(scroll, targetScroll, maxMove);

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

    public void Render(bool active, float scale)
    {
        var chatLog = GetChatLog(active);
        if (chatLog.Count == 0)
            return;

        var settings = MiaoNetModule.Settings;
        const float Margin = 16f;
        const float Padding = 8f;

        float lineHeight = MiaoNetFont.ENZhsLineHeight * scale;
        float inputBoxTopY = Engine.Height - Margin - lineHeight - Padding * 2f;
        float tabViewTopY = inputBoxTopY - lineHeight - Padding * 2f;

        float messageLineHeight = lineHeight + 2 * settings.ChatMessagePadding;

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
            DrawSingleMessage(chatLog[firstVisibleMessageIndex + 1], baseLoc.X, pCurY, alpha);
        }

        float maxHeightV = (active ? settings.ActiveChatHeightValue : settings.IdleChatHeightValue) * baseY;
        maxHeightV = (int)(maxHeightV / messageLineHeight) * messageLineHeight;
        int nextInvisibleMessageIndex = -1;
        for (int i = firstVisibleMessageIndex; i >= 0; i--)
        {
            if (curY < baseLoc.Y - maxHeightV)
            {
                nextInvisibleMessageIndex = i;
                break;
            }

            if (!DrawSingleMessage(chatLog[i], baseLoc.X, curY, 1f))
                break;

            curY -= messageLineHeight;
        }
        if (nextInvisibleMessageIndex > 0)
        {
            float alpha = 1f - (baseLoc.Y - maxHeightV - curY) / messageLineHeight;
            DrawSingleMessage(chatLog[nextInvisibleMessageIndex], baseLoc.X, curY, alpha);
        }

        bool DrawSingleMessage(ChatItem item, float x, float y, float alpha)
        {
            var state = getOrInitViewState(item);
            float fade = active ? 1f : state.FadeOut;
            if (fade == 0f)
                return false;

            item.Render(x, y, fade * alpha, settings.ChatBackgroundOpacityValue, settings.ChatTextOpacityValue,
                settings.ChatMessagePadding, scale, settings.FancyFoldCounter, counterAnimClock,
                1f - state.CounterPopTimer / FoldCounter.PopDuration);
            return true;
        }
    }

    public void CleanUp()
    {
        viewStates.Clear();
    }
}
