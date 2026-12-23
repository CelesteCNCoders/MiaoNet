using System.Collections.Concurrent;
using System.Globalization;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal sealed class CompanionComponent : MiaoNetComponent
{
    private readonly HashSet<CompanionPeer> peers = [];
    private readonly Queue<object> messages = new();
    private readonly ConcurrentDictionary<string, string> avatars = new();
    private readonly Dictionary<MTexture, string?> iconKeys = new();
    private readonly ConcurrentDictionary<string, byte[]> icons = new();
    private CompanionServer? server;
    private string? session;
    private int revision;
    private PlayerGlobalFlags selfFlags;
    private bool avatarsChanged;
    private long nextRefresh;

    public CompanionComponent(MiaoNetContext context) : base(context)
    {
        var packets = context.PacketProcessor;
        packets.ChatMessageReceived += ChatReceived;
        packets.EmoteReceived += Emote;
        packets.EmoteTextReceived += EmoteText;
        packets.PlayerJoined += player => Presence(player, true);
        packets.PlayerLeft += player => Presence(player, false);
        MiaoNetModule.Settings.SettingsChanged += SettingsChanged;
    }

    private void SettingsChanged(MiaoNetModuleSettings settings, SettingsCategory category)
    {
        if (category != SettingsCategory.LiveMode)
            return;
        if (settings.LiveModeSetting == LiveModeOption.Off)
            Stop();
        else if (server is null)
            Start();
    }

    private void Start()
    {
        try
        {
            server = new CompanionServer(
                peer => context.QueueOnMainThread(() => Attach(peer)),
                (peer, json) =>
                {
                    var request = CompanionProtocol.Parse(json);
                    context.QueueOnMainThread(() => Send(peer, request));
                },
                peer => context.QueueOnMainThread(() => peers.Remove(peer)),
                key => avatars.GetValueOrDefault(key),
                key => icons.GetValueOrDefault(key),
                e => Logger.LogDetailed(e, LT.MiaoNetRC)
            );
        }
        catch (Exception e)
        {
            Logger.LogDetailed(e, LT.MiaoNetRC);
            context.StatusComponent.ShowStatusMessage(Dialog.Get("miaonet_web_start_failed"));
            return;
        }
        if (HasState)
            OnConnected();
    }

    public void Open()
    {
        if (server is null)
            Start();
        if (server is not null && SDL2.SDL.SDL_OpenURL(server.OpenUrl) != 0)
        {
            TextInput.SetClipboardText(server.OpenUrl);
            context.StatusComponent.ShowStatusMessage(Dialog.Get("miaonet_web_open_failed"));
        }
    }

    public void Stop()
    {
        server?.Dispose();
        server = null;
        peers.Clear();
        OnDisconnected();
    }

    public override void OnConnected()
    {
        if (server is null)
            return;
        session = Guid.NewGuid().ToString("N");
        foreach (var player in ClientState.AllPlayers)
            AvatarLoaded(player);
        if (ClientState.JoinMessage.Length != 0)
            messages.Enqueue(Message("server", DateTime.UtcNow, null, ClientState.JoinMessage));
        if (peers.Count != 0)
            Broadcast(Snapshot());
    }

    public override void OnDisconnected()
    {
        session = null;
        messages.Clear();
        avatars.Clear();
        iconKeys.Clear();
        icons.Clear();
        if (peers.Count != 0)
            Broadcast(Snapshot());
    }

    private void Attach(CompanionPeer peer)
    {
        if (peer.IsClosed || server is null)
            return;
        peers.Add(peer);
        peer.Send(Snapshot());
    }

    private void Broadcast(object notification)
    {
        foreach (var peer in peers)
            peer.Send(notification);
    }

    private object Snapshot()
    {
        var state = context.ClientState;
        return new
        {
            type = "snapshot",
            session,
            language = GameLanguage.GetRCLang(Dialog.Language.Id),
            server = $"{context.TargetServer}:{context.TargetPort}",
            selfId = state?.Self.ID,
            showAvatar = state?.ShowAvatar ?? false,
            debugMapIcon = state is null ? null : IconKey(context.PlayerListComponent.DebugMapIcon),
            statusIcons = state is null ? [] : context.PlayerListComponent.StatusIcons
                .Select(icon => new { icon.Flag, key = IconKey(icon.Texture) }).ToArray(),
            channels = state?.ChatChannels.Select(c => new
            {
                id = c.ID, name = c.DisplayName, c.Key, c.Prefix, color = CompanionProtocol.Hex(c.Color), c.CanSend
            }).ToArray() ?? [],
            groups = state is null ? [] : Groups(context.PlayerListComponent.GetChannels()),
            messages = messages.ToArray()
        };
    }

    public override void Update()
    {
        if (peers.Count == 0 || Environment.TickCount64 < nextRefresh)
            return;
        nextRefresh = Environment.TickCount64 + 250;
        var list = context.PlayerListComponent;
        var channels = list.GetChannels();
        if (list.Revision == revision && ClientState.Self.GlobalFlags == selfFlags && !avatarsChanged)
            return;
        revision = list.Revision;
        selfFlags = ClientState.Self.GlobalFlags;
        avatarsChanged = false;
        Broadcast(new { type = "players", groups = Groups(channels) });
    }

    public void AvatarLoaded(OnlinePlayer player)
    {
        if (session is null || player.AvatarPath is null)
            return;
        avatars[AvatarKey(player)] = player.AvatarPath;
        avatarsChanged = true;
    }

    private string AvatarKey(OnlinePlayer player) => $"{session}-{player.ID}";

    private string? IconKey(MTexture? icon)
    {
        if (icon is null)
            return null;
        if (iconKeys.TryGetValue(icon, out string? key))
            return key;

        try
        {
            // Read only the icon rectangle, never the entire GUI atlas. FNA uses premultiplied alpha.
            var texture = icon.Texture.Texture_Safe;
            var rect = icon.ClipRect;
            var pixels = new Color[rect.Width * rect.Height];
            texture.GetData(0, rect, pixels, 0, pixels.Length);
            foreach (ref Color pixel in pixels.AsSpan())
            {
                int alpha = pixel.A;
                if (alpha is > 0 and < 255)
                    pixel = new Color(pixel.R * 255 / alpha, pixel.G * 255 / alpha, pixel.B * 255 / alpha, alpha);
            }
            using var copy = new Microsoft.Xna.Framework.Graphics.Texture2D(texture.GraphicsDevice, rect.Width, rect.Height);
            copy.SetData(pixels);
            using var png = new MemoryStream();
            copy.SaveAsPng(png, rect.Width, rect.Height);
            key = $"{session}-{iconKeys.Count}";
            icons[key] = png.ToArray();
        }
        catch (Exception e)
        {
            Logger.LogDetailed(e, LT.MiaoNetRC);
        }
        iconKeys.Add(icon, key);
        return key;
    }

    // Do not hand the transport mutable game objects, even behind a lazy enumerable.
    private object[] Groups(IReadOnlyList<PlayerListComponent.PlayerListChannelEntry> channels)
        => channels.Select(group => new
        {
            id = group.Channel.ID,
            group.Channel.Info.Name,
            players = group.Players.Select(entry => new
            {
                id = entry.Player.ID,
                entry.Player.Info.Name,
                entry.Player.Info.DisplayName,
                color = CompanionProtocol.Hex(entry.Player.Info.Color),
                avatar = entry.Player.AvatarPath is null ? null : AvatarKey(entry.Player),
                flags = entry.Player.GlobalFlags,
                ping = entry.Player.LastPing,
                map = entry.MapName,
                mapIcon = IconKey(entry.AreaIconTexture),
                mapColor = CompanionProtocol.Hex(entry.MapNameColor),
                sideColor = CompanionProtocol.Hex(entry.MapSideColor),
                installed = entry.MapName is not null && entry.IsLocallyKnownMap,
                sid = entry.Player.Location.Map.Sid,
                side = entry.AreaModeText,
                room = entry.MapRoom,
                debugMap = entry.Player.Location.IsInDebugMap
            }).ToArray()
        }).ToArray();

    private void Presence(OnlinePlayer player, bool joined)
    {
        if (session is null)
            return;
        if (!joined)
            avatars.TryRemove(AvatarKey(player), out _);
        if (!MiaoNetModule.Settings.PlayerPresenceMessages)
            return;
        var templates = ClientState.PlayerPresenceMessage;
        string text = PFormat.Format(CultureInfo.CurrentCulture, joined ? templates.PlayerJoined : templates.PlayerLeft, player.Info.Name);
        Publish(Message("server", DateTime.UtcNow, player, text));
    }

    private void ChatReceived(OnlinePlayer? player, PacketChatMessage packet)
    {
        if (session is null)
            return;
        string kind = packet.Type switch
        {
            ChatMessageType.Channel => "chat",
            ChatMessageType.PrivateMessage => "private",
            _ => "server"
        };
        Publish(Message(kind, packet.DateTime, player, packet.Content, packet.ChatChannelID));
    }

    public void Emote(OnlinePlayer player, EmoteData emote)
    {
        if (session is not null)
            EmoteText(player, CompanionProtocol.FormatEmote(emote));
    }

    public void EmoteText(OnlinePlayer player, string text)
    {
        if (session is not null)
            Publish(Message("emote", DateTime.UtcNow, player, text));
    }

    public void SentPrivateMessage(DateTime time, OnlinePlayer player, string text)
    {
        if (session is not null)
            Publish(Message("sent", time, player, text));
    }

    private object Message(string kind, DateTime time, OnlinePlayer? player, string text, int? channelId = null)
    {
        bool mentionsSelf = false;
        object[]? segments = null;
        if (kind is "chat" or "private" or "sent")
        {
            var parsed = ChatMessageFactory.ParseContent(ClientState, text, Color.White, kind == "sent" ? null : ClientState.Self.Info.Name);
            mentionsSelf = parsed.MentionsSelf;
            segments = parsed.Segments.Select(s => new { s.Text, color = CompanionProtocol.Hex(s.Color), s.Style }).ToArray();
        }
        return new
        {
            kind,
            time = DateTime.SpecifyKind(time, DateTimeKind.Utc),
            playerId = player?.ID,
            name = player?.Info.DisplayName,
            color = player is null ? null : CompanionProtocol.Hex(player.Info.Color),
            channelId, text, mentionsSelf, segments
        };
    }

    private void Publish(object message)
    {
        if (messages.Count == CompanionProtocol.MessageLimit)
            messages.Dequeue();
        messages.Enqueue(message);
        Broadcast(new { type = "message", message });
    }

    private void Send(CompanionPeer peer, CompanionProtocol.SendRequest? request)
    {
        if (peer.IsClosed || !peers.Contains(peer))
            return;
        void Reply(string? error) => peer.Send(new { type = "result", id = request?.Id, error });
        if (session is null || request?.Session != session)
        {
            Reply("session");
            return;
        }
        switch (request.CreatePacket(ClientState, session))
        {
            case PacketSendChatMessage chat:
                Reply(context.TryQueuePacket(chat) ? null : "unavailable");
                break;
            case PacketSendPrivateChatMessage whisper:
                var other = ClientState.GetPlayer(whisper.TargetPlayerID);
                context.Request(whisper, result =>
                {
                    if (request.Session != session)
                        return;
                    if (!result.TryGetResponse(out var response))
                        Reply("unavailable");
                    else if (response.Result != PacketSendPrivateChatMessageResponse.SendResult.Success)
                        Reply(response.Result == PacketSendPrivateChatMessageResponse.SendResult.Denied ? "denied" : "left");
                    else
                    {
                        SentPrivateMessage(response.DateTime, other, whisper.Content);
                        Reply(null);
                    }
                });
                break;
            default:
                Reply("invalid");
                break;
        }
    }
}
