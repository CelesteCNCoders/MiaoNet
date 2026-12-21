using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

internal delegate void PlayerNotificationHandler<TPacket>(OnlinePlayer player, TPacket packet);

/// <summary>
/// Routes inbound business packets to the game state and raises the corresponding events.
/// Responses are consumed by the session before they reach this router, so only
/// notifications and server-initiated requests arrive here.
/// </summary>
internal sealed class ClientPacketProcessor
{
    private readonly PlayerFrameBuffer frameBuffer;
    private readonly ClientPacketDispatcher<ClientState> dispatcher;

    public ClientPacketProcessor(PlayerFrameBuffer frameBuffer, ClientRequestHandler requestHandler)
    {
        this.frameBuffer = frameBuffer;

        ClientPacketHandlerRegister<ClientState> r = new();
        RegisterPacketHandlers(r, requestHandler);
        dispatcher = new(r);
    }

    public event Action<OnlinePlayer>? PlayerJoined;
    public event Action<OnlinePlayer>? PlayerLeft;
    public event PlayerNotificationHandler<PacketPlayerFrame>? PlayerFrameNotification;
    public event Action<OnlinePlayer, bool>? PlayerLocationChanged;
    public event Action<PacketPlayerLocationChangedResponse>? PlayerLocationChangeResponded;
    public event Action<OnlinePlayer?, PacketChatMessage>? ChatMessageReceived;
    public event Action<OnlinePlayer, EmoteData>? EmoteReceived;
    public event Action<OnlinePlayer, string>? EmoteTextReceived;
    public event Action<OnlinePlayer, LiveStateType, Vector2>? PlayerLiveStateNotification;
    public event Action<OnlinePlayer, PlayerGlobalFlags>? PlayerGlobalFlagsChanged;
    public event Action<OnlinePlayer, Color, float>? PlayerCreatedFireworks;
    public event Action? PingDataReceived;
    public event Action<OnlinePlayer, PlayerPlayedAudio>? PlayerAudioPlayed;
    public event Action<OnlinePlayer, Vector2?>? PlayerGrabPlayer;
    public event Action<OnlinePlayer>? PlayerGrabJumpOut;
    public event Action? SelfChannelMoved;
    public event Action<OnlinePlayer>? PlayerChannelMoved;
    public event Action<PacketPlayerChannelMoveFailed>? SelfChannelMoveFailed;

    public void Dispatch(ClientState state, EnvelopedPacket frame)
    {
        bool handled = dispatcher.DispatchPacket(state, frame.Envelope, frame.Packet);
        if (!handled)
            Logger.Warn(LT.MiaoNet, $"Unhandled packet type: {frame.Packet.GetType()}.");
    }

    private void RegisterPacketHandlers(
        ClientPacketHandlerRegister<ClientState> r,
        ClientRequestHandler requestHandler
    )
    {
        r.Register<PacketPlayerJoined>(HandlePacket);
        r.Register<PacketPlayerLeft>(HandlePacket);
        r.Register<PacketPlayerFrame>(HandlePacket);
        r.Register<PacketPlayerLocationChangedNotification>(HandlePacket);
        r.Register<PacketPlayerLocationChangedResponse>(HandlePacket);
        r.Register<PacketChatMessage>(HandlePacket);
        r.Register<PacketEmote>(HandlePacket);
        r.Register<PacketEmoteText>(HandlePacket);
        r.Register<PacketPlayerLiveState>(HandlePacket);
        r.Register<PacketUpdateGlobalFlag>(HandlePacket);
        r.Register<PacketBeTeleportedRequest>(requestHandler.HandlePacket);
        r.Register<PacketPingData>(HandlePacket);
        r.Register<PacketCreateFireworks>(HandlePacket);
        r.Register<PacketDisconnected>(HandlePacket);
        r.Register<PacketPlayerGrabPlayer>(HandlePacket);
        r.Register<PacketPlayerGrabJumpOut>(HandlePacket);
        r.Register<PacketPlayerPlayedAudio>(HandlePacket);
        r.Register<PacketPlayerChannelMovedResponse>(HandlePacket);
        r.Register<PacketPlayerChannelMovedNotification>(HandlePacket);
        r.Register<PacketChannelCreated>(HandlePacket);
        r.Register<PacketPlayerChannelMoveFailed>(HandlePacket);
    }

    // The session reports its termination through Completion, so a disconnect packet that
    // still reaches the game side is informational only.
    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketDisconnected packet)
        => Logger.Info(
            LT.MiaoNetConnection,
            $"Received a disconnect packet: reason {packet.Reason}, message \"{packet.Message}\"."
        );

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerJoined packet)
    {
        var player = state.OnNewPlayerJoined(packet.ChannelID, packet.PlayerID, packet.PlayerInfo, PlayerGlobalFlags.None);
        PlayerJoined?.Invoke(player);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerLeft packet)
    {
        int playerID = packet.PlayerID;
        var player = state.GetPlayer(playerID);
        state.OnPlayerLeft(playerID);
        frameBuffer.Remove(playerID);
        PlayerLeft?.Invoke(player);
        player.State = null;
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerFrame packet)
    {
        if (!state.IsMapSynchronized)
            return;

        var player = state.GetPlayer(envelope.SenderPlayerID);
        var playerState = player.State;
        if (playerState is not null)
        {
            playerState.ApplyDelta(packet.StateDelta);
        }
        else
        {
            Logger.Warn(LT.MiaoNetSync, $"Received a frame notification for {player.Info}, but there is no initial state.");
            return;
        }
        frameBuffer.Enqueue(player.ID, packet.StateDelta);
        PlayerFrameNotification?.Invoke(player, packet);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerLocationChangedNotification packet)
    {
        int playerID = envelope.SenderPlayerID;
        var player = state.GetPlayer(playerID);
        player.Location = packet.Location;
        var initialState = state.IsMapSynchronized ? packet.InitialState : null;
        bool roomOnly = initialState is null
            && packet.Location.IsInMap
            && state.Self.Location.Map == packet.Location.Map;

        if (!roomOnly)
        {
            player.State = initialState;
            frameBuffer.Remove(playerID);
        }

        PlayerLocationChanged?.Invoke(player, roomOnly);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerLocationChangedResponse packet)
    {
        state.RemoteMapEpoch = packet.MapEpoch;
        if (!state.IsMapSynchronized)
            return;

        frameBuffer.Clear();
        foreach (var playerInMap in packet.Players)
            state.ApplyPlayerMovedInitialData(playerInMap);
        PlayerLocationChangeResponded?.Invoke(packet);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketChatMessage packet)
    {
        OnlinePlayer? player = null;
        if (packet.SourcePlayer is not null)
            player = state.GetPlayerOrSelf((int)packet.SourcePlayer);
        ChatMessageReceived?.Invoke(player, packet);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketEmote packet)
    {
        if (!state.IsMapSynchronized)
            return;
        var player = state.GetPlayer(envelope.SenderPlayerID);
        EmoteReceived?.Invoke(player, packet.Emote);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketEmoteText packet)
    {
        if (!state.IsMapSynchronized)
            return;
        var player = state.GetPlayer(envelope.SenderPlayerID);
        EmoteTextReceived?.Invoke(player, packet.Text);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerLiveState packet)
    {
        if (!state.IsMapSynchronized)
            return;

        var player = state.GetPlayer(envelope.SenderPlayerID);
        if (packet.Type is not LiveStateType.Die)
        {
            var playerState = player.State;
            if (playerState is not null)
            {
                playerState.Position = packet.Vector2;
            }
            else
            {
                Logger.Warn(LT.MiaoNetSync, $"Received a live state notification for {player.Info}, but there is no initial state.");
            }
        }
        PlayerLiveStateNotification?.Invoke(player, packet.Type, packet.Vector2);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketUpdateGlobalFlag packet)
    {
        var player = state.GetPlayer(envelope.SenderPlayerID);
        var p = player.GlobalFlags;
        player.GlobalFlags = packet.Flags;
        PlayerGlobalFlagsChanged?.Invoke(player, p);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPingData packet)
    {
        foreach (var (playerID, ping) in packet.Data)
            if (state.TryGetPlayerOrSelf(playerID, out var player))
                player.LastPing = ping;
        PingDataReceived?.Invoke();
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerGrabPlayer packet)
    {
        if (state.IsMapSynchronized)
            PlayerGrabPlayer?.Invoke(state.GetPlayer(packet.PlayerID), packet.IsRelease ? packet.Force : null);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerGrabJumpOut packet)
    {
        if (state.IsMapSynchronized)
            PlayerGrabJumpOut?.Invoke(state.GetPlayer(packet.PlayerID));
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerPlayedAudio packet)
    {
        if (state.IsMapSynchronized)
            PlayerAudioPlayed?.Invoke(state.GetPlayer(envelope.SenderPlayerID), packet.PlayerPlayedAudio);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketCreateFireworks packet)
    {
        if (!state.IsMapSynchronized)
            return;
        var player = state.Players[envelope.SenderPlayerID];
        PlayerCreatedFireworks?.Invoke(player, packet.Color, packet.InitialSpeed);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerChannelMovedResponse packet)
    {
        state.OnSelfChannelMove(packet.ChannelID, packet.ChannelPlayers);
        if (state.IsMapSynchronized && packet.Players is not null)
        {
            foreach (var playerInMap in packet.Players)
                state.ApplyPlayerMovedInitialData(playerInMap);
        }
        frameBuffer.Clear();
        SelfChannelMoved?.Invoke();
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerChannelMovedNotification packet)
    {
        int playerID = envelope.SenderPlayerID;
        state.OnPlayerChannelMove(playerID, packet.ChannelID, packet.Presence, out var player);
        if (state.IsMapSynchronized && packet.InitialData is not null)
            state.ApplyPlayerMovedInitialData(player, packet.InitialData.Value);
        frameBuffer.Remove(playerID);
        PlayerChannelMoved?.Invoke(player);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketChannelCreated packet)
    {
        state.OnNewChannelCreated(packet.ChannelID, packet.ChannelInfo);
    }

    private void HandlePacket(ClientState state, PacketEnvelope envelope, PacketPlayerChannelMoveFailed packet)
    {
        SelfChannelMoveFailed?.Invoke(packet);
    }
}
