using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

/// <summary>头像单独保留原色，头衔和昵称共享一条渐变。聊天记录只持有创建时的文字与配色。</summary>
internal sealed class PlayerName : IChatTextDecoration
{
    internal string Text { get; }
    internal string Avatar { get; }
    internal string FullText { get; }
    internal Color Color { get; }
    internal NameGradient? Gradient { get; }

    internal PlayerName(PlayerInfo info, string avatar)
    {
        Text = info.DisplayName;
        Avatar = avatar;
        FullText = avatar + Text;
        Color = info.Color;
        Gradient = info.Gradient;
    }

    internal ChatTextSegment AsSegment() => new(Color, FullText) { Decoration = Gradient is null ? null : this };
}
