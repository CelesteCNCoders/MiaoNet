using System.Globalization;
using System.Text;
using System.Text.Json;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal static class CompanionProtocol
{
    public const int MessageLimit = 150;
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal sealed class SendRequest
    {
        public string? Type { get; init; }
        public int? Id { get; init; }
        public string? Session { get; init; }
        public int? ChannelId { get; init; }
        public int? PlayerId { get; init; }
        public string? Text { get; init; }

        public IContextualPacket? CreatePacket(ClientState state, string session)
        {
            if (Type != "send" || Id is null || Session != session || Text is null || Text.Length > 64 || string.IsNullOrWhiteSpace(Text))
                return null;

            if (PlayerId is int playerId && ChannelId is null && state.TryGetPlayer(playerId, out _))
                return new PacketSendPrivateChatMessage(playerId, Text.Trim());
            if (ChannelId is int channelId && PlayerId is null && state.TryGetChatChannel(channelId, out var channel) && channel.CanSend)
                return new PacketSendChatMessage(channelId, Text.Trim());
            return null;
        }
    }

    public static SendRequest? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<SendRequest>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    // Image emotes arrive as parsed fields, not the sender's original spelling.
    public static string FormatEmote(EmoteData emote)
    {
        StringBuilder text = new();
        text.Append(emote.Category switch
        {
            EmoteAtlasCategory.Gameplay => 'g',
            EmoteAtlasCategory.Gui => 'i',
            EmoteAtlasCategory.Portrait => 'p',
            _ => '?'
        });
        if (emote.Fps != EmoteData.DefaultFps)
            text.Append(emote.Fps.ToString(CultureInfo.InvariantCulture));
        text.Append(':').Append(emote.Prefix);
        foreach (string frame in emote.Frames)
            if (frame.Length != 0)
                text.Append(' ').Append(frame);
        if (!emote.Loop)
            text.Append(" !");
        return text.ToString();
    }
}
