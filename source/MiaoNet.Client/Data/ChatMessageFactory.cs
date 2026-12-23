using System.Collections.Immutable;
using System.Globalization;
using Celeste.Mod.ChatInputBox;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

public static class ChatMessageFactory
{
    private static readonly Color ColorChatContent = Color.White;
    private static readonly Color ColorPrivateChat = Color.LightGray;
    private static readonly Color ColorPrivateChatReceived = Color.DarkGray;
    private static readonly Color ColorMention = Color.Gold;

    public static ReceivedChatMessage CreateReceived(ClientState state, OnlinePlayer? sender, PacketChatMessage packet)
    {
        if (packet.Type is ChatMessageType.Server or ChatMessageType.ServerChat)
            return new ReceivedChatMessage(MiaoNetChatText.CreateAnnouncement(packet.Content), false, []);

        string? selfName = state.Self.Info.Name;
        var (segments, mentionsSelf) = ParseContent(state, packet.Content, ContentColor(packet.Type), selfName);

        ChatText? text = packet.Type switch
        {
            ChatMessageType.Channel => CreateChannelMessage(state, packet.ChatChannelID, sender, segments),
            ChatMessageType.PrivateMessage => CreatePrivateChat(state, sender!, segments),
            _ => null
        };

        return new ReceivedChatMessage(text, mentionsSelf, segments);
    }

    public static ChatText CreateSentPrivateMessage(ClientState state, OnlinePlayer other, string text)
    {
        var (segments, _) = ParseContent(state, text, ColorPrivateChat, selfName: null);
        return CreateSentPrivateChat(state, other, state.Self, segments);
    }

    // The key and the line to show once folded, for player messages only.
    // Channel chats drop the sender name since messages from different senders fold together,
    // while private messages fold per sender so their prefix and name stay accurate.
    public static (string? Key, ChatText? FoldedText) CreateFoldInfo(ClientState state, OnlinePlayer? sender, PacketChatMessage packet, ImmutableArray<ChatTextSegment> content)
    {
        if (packet.Type == ChatMessageType.Channel && packet.ChatChannelID is int channelID)
        {
            ChatText foldedText = state.TryGetChatChannel(channelID, out var channel)
                && !string.IsNullOrEmpty(channel.Prefix)
                ? CreatePrefixedContent(channel.Color, channel.Prefix, content)
                : new ChatText(content);
            return (string.Create(CultureInfo.InvariantCulture, $"ch:{channelID}:{packet.Content}"), foldedText);
        }

        if (packet.Type == ChatMessageType.PrivateMessage)
        {
            return (
                string.Create(CultureInfo.InvariantCulture, $"pm:{packet.SourcePlayer}:{packet.Content}"),
                CreatePrivateChat(state, sender!, content)
            );
        }

        return (null, null);
    }

    private static ChatText CreateChannelMessage(ClientState state, int? chatChannelID, OnlinePlayer? sender, ImmutableArray<ChatTextSegment> content)
    {
        string prefix = string.Empty;
        Color prefixColor = ColorChatContent;
        if (chatChannelID is int id
            && state.TryGetChatChannel(id, out var channel))
        {
            prefix = channel.Prefix;
            prefixColor = channel.Color;
        }

        var builder = ImmutableArray.CreateBuilder<ChatTextSegment>(content.Length + 4);
        if (!string.IsNullOrEmpty(prefix))
        {
            builder.Add(new ChatTextSegment(prefixColor, prefix));
            builder.Add(new ChatTextSegment(ColorChatContent, " "));
        }
        if (sender is not null)
        {
            builder.Add(new ChatTextSegment(sender.Info.Color, sender.GetDisplayName(true, state.ShowAvatar)));
            builder.Add(new ChatTextSegment(ColorChatContent, ": "));
        }
        builder.AddRange(content);
        return new ChatText(builder.ToImmutable());
    }

    private static ChatText CreatePrefixedContent(Color prefixColor, string prefix, ImmutableArray<ChatTextSegment> content)
        => new ChatText([
            new(prefixColor, prefix),
            new(ColorChatContent, " "),
            ..content
        ]);

    private static ChatText CreatePrivateChat(ClientState state, OnlinePlayer sender, ImmutableArray<ChatTextSegment> content)
        => new ChatText([
            new(
                ColorPrivateChatReceived,
                PFormat.Format(
                    CultureInfo.CurrentCulture,
                    Dialog.Clean("miaonet_chat_whisper_received"),
                    sender.GetDisplayName(false, state.ShowAvatar)
                )
            ),
            new(ColorPrivateChat, ": "),
            ..content
        ]);

    private static ChatText CreateSentPrivateChat(ClientState state, OnlinePlayer other, OnlinePlayer self, ImmutableArray<ChatTextSegment> content)
        => new ChatText([
            new(
                ColorPrivateChatReceived,
                PFormat.Format(
                    CultureInfo.CurrentCulture,
                    Dialog.Clean("miaonet_chat_whisper_sent"),
                    other.GetDisplayName(false, state.ShowAvatar),
                    self.GetDisplayName(false, state.ShowAvatar)
                )
            ),
            new(ColorPrivateChat, ": "),
            ..content
        ]);

    private static Color ContentColor(ChatMessageType type)
        => type == ChatMessageType.PrivateMessage ? ColorPrivateChat : ColorChatContent;

    // selfName can be null if we don't care about MentionsSelf(for sent private messages)
    internal static (ImmutableArray<ChatTextSegment> Segments, bool MentionsSelf) ParseContent(ClientState state, string text, Color defaultColor, string? selfName)
    {
        if (string.IsNullOrEmpty(text))
            return (ChatText.Parse(text, defaultColor), false);

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (OnlinePlayer p in state.AllPlayers)
        {
            if (!string.IsNullOrEmpty(p.Info.Name))
                names.Add(p.Info.Name);
        }
        if (names.Count == 0)
            return (ChatText.Parse(text, defaultColor), false);

        bool mentionsSelf = false;
        var builder = ImmutableArray.CreateBuilder<ChatTextSegment>();
        foreach (ChatTextSegment segment in ChatText.Parse(text, defaultColor))
            mentionsSelf |= ChatMentionColorizer.Colorize(builder, segment, names, selfName, ColorMention);
        return (builder.DrainToImmutable(), mentionsSelf);
    }
}

public readonly struct ReceivedChatMessage
{
    public ChatText? Text { get; }

    public bool MentionsSelf { get; }

    // parsed content segments, handed to fold info so the content is parsed only once
    public ImmutableArray<ChatTextSegment> Content { get; }

    public ReceivedChatMessage(ChatText? text, bool mentionsSelf, ImmutableArray<ChatTextSegment> content)
    {
        Text = text;
        MentionsSelf = mentionsSelf;
        Content = content;
    }
}
