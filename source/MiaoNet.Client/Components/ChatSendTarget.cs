using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class ChatSendTarget
{
    private List<ChatChannelInfo> channels = [];
    private int selectedIndex;
    private int? temporaryIndex;

    private int CurrentIndex => temporaryIndex ?? selectedIndex;
    public ChatChannelInfo? Current => channels.Count == 0 ? null : channels[CurrentIndex];

    public ChatChannelInfo? GetIndicator(int? viewedChannelID)
    {
        if (Current is not { } channel)
            return null;
        bool viewingDefault = viewedChannelID is null && CurrentIndex == 0;
        if (string.IsNullOrEmpty(channel.Prefix) && (viewingDefault || viewedChannelID == channel.ID))
            return null;
        return channel;
    }

    public void SetChannels(IEnumerable<ChatChannelInfo> available)
    {
        channels = available.Where(channel => channel.CanSend).ToList();
        SelectIndex(0);
    }

    public void FollowTab(int? channelID)
    {
        int index = channels.FindIndex(channel => channel.ID == channelID);
        SelectIndex(Math.Max(0, index));
    }

    public void SelectChannel(int channelID)
    {
        int index = channels.FindIndex(channel => channel.ID == channelID);
        if (index >= 0)
            SelectIndex(index);
    }

    private void SelectIndex(int index)
    {
        selectedIndex = index;
        ClearTemporaryTarget();
    }

    public void Cycle()
    {
        if (channels.Count > 0)
            temporaryIndex = (CurrentIndex + 1) % channels.Count;
    }

    public void ClearTemporaryTarget() => temporaryIndex = null;
}
