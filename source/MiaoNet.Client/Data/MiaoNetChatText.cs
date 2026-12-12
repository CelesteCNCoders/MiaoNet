using System.Collections.Immutable;
using System.Globalization;
using Celeste.Mod.ChatInputBox;

namespace Celeste.Mod.MiaoNet;

public static class MiaoNetChatText
{
    private static readonly Color ColorCommand = Color.LightGray;
    private static readonly Color ColorCommandEcho = Color.DodgerBlue;
    private static readonly Color ColorCommandError = Color.IndianRed;
    private static readonly Color ColorAnnouncements = new Color(0x1b, 0xc2, 0xff);

    public static ChatText CreateAnnouncement(string text)
        => new ChatText(ChatText.Parse(text, ColorAnnouncements));

    public static ChatText CreateCommandTip(string text)
        => new ChatText([new(ColorCommand, text)]);

    public static ChatText CreateCommandEcho(string text)
        => new ChatText([new(ColorCommandEcho, text)]);

    public static ChatText CreateCommandError(string text)
        => new ChatText([new(ColorCommandError, text)]);

    internal static ChatText CreateHereResult(HereCommandScope.Type scope, IReadOnlyList<OnlinePlayer> players, bool showAvatar)
    {
        string scopeName = Dialog.Get($"miaonet_commands_here_scope_{scope}");
        string header = PFormat.Format(CultureInfo.CurrentCulture, Dialog.Get("miaonet_commands_here_header"), scopeName, players.Count);
        var message = ImmutableArray.CreateBuilder<ChatTextSegment>();
        message.Add(new ChatTextSegment(ColorCommand, players.Count > 0 ? header + " " : header));

        var separator = new ChatTextSegment(ColorCommand, Dialog.Get("miaonet_commands_here_separator"));
        for (int i = 0; i < players.Count; i++)
        {
            if (i > 0)
                message.Add(separator);
            OnlinePlayer player = players[i];
            string name = player.GetDisplayName(includePrefix: true, includeAvatarEmoji: showAvatar);
            message.Add(new ChatTextSegment(player.Info.Color, name));
        }

        return new ChatText(message.ToImmutable());
    }
}
