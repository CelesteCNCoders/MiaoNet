using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using MiaoNet.ClientShared;
using MiaoNet.Shared;
using Microsoft.Xna.Framework.Graphics;

namespace Celeste.Mod.MiaoNet;

public sealed partial class MiaoNetContext
{
    private ConnectionState? connectionState;
    private bool pendingConnect;
    private readonly ConcurrentQueue<Action> mainThreadQueue;

    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(10);
    private readonly PlayerFrameBuffer frameBuffer = new();
    private readonly AvatarLoader avatarLoader = new();
    private readonly ComponentHost componentHost;
    private readonly MainThreadRequestAdapter requestAdapter;
    private readonly ClientPacketProcessor packetProcessor;
    private readonly ModNetwork network;

    private bool hasComponentFocus;

    public event Action<ClientState>? ClientInitialized;

#if DEBUG
    public string TargetServer { get; set; } = "127.0.0.1";
#else
    public string TargetServer { get; set; } = "s.saplonily.top";
#endif

    public int TargetPort { get; set; } = 21473;

    public bool HasComponentFocus
    {
        get => hasComponentFocus;
        set { SafeGuard.Assert(hasComponentFocus != value); hasComponentFocus = value; }
    }

    public bool IsSuitableToOpenUI
    {
        get
        {
            var scene = Engine.Scene;
#pragma warning disable IDE0260
            return scene.Entities.Any(e => e is KeyboardConfigUI or ButtonConfigUI) == false &&
                   // we can't check TextInputEXT.IsTextInputActive since ImGuiHelper is always activating it
                   ((scene as Overworld)?.Current is not OuiFileNaming and not UI.OuiModOptionString) &&
                   !scene.Entities.OfType<TextMenu>().Any(m => m.Items.Any(i => i is TextMenuExt.Modal { Visible: true })) &&
                   // do not open ui when it's teleporting using CollabLobbyUI
                   // but why level.Overlay is null at this time??
                   scene is not LevelLoader &&
                   !HasComponentFocus &&
                   (scene as Level)?.Overlay == null;
#pragma warning restore IDE0260
        }
    }

    public bool HasConnection => connectionState is ConnectedState;

    public bool IsConnecting => connectionState is ConnectingState;

    public bool IsConnected => connectionState is ConnectedState;

    public bool IsDisconnecting => connectionState is DisconnectingState;

    public bool IsBusy => connectionState is not null;

    public ClientState? ClientState => (connectionState as ConnectedState)?.ClientState;

    internal ClientPacketProcessor PacketProcessor => packetProcessor;

    internal PlayerFrameBuffer FrameBuffer => frameBuffer;

    public MainComponent MainComponent => componentHost.MainComponent;

    public PlayerListComponent PlayerListComponent => componentHost.PlayerListComponent;

    public EmoteComponent EmoteComponent => componentHost.EmoteComponent;

    public ChatComponent ChatComponent => componentHost.ChatComponent;

    public StatusComponent StatusComponent => componentHost.StatusComponent;

    internal MiaoNetContext(ModNetwork network)
    {
        this.network = network;
        RuntimeHelpers.RunClassConstructor(typeof(MiaoNetFont).TypeHandle);

        mainThreadQueue = new();
        requestAdapter = new();
        ClientRequestHandler requestHandler = new(this);
        packetProcessor = new(frameBuffer, requestHandler);
        packetProcessor.PlayerJoined += LoadAvatarFor;
        componentHost = new(this);
        packetProcessor.PlayerProtocolsReceived += network.PlayerJoined;
        packetProcessor.PlayerLeft += network.PlayerLeft;
        packetProcessor.ModMessageReceived += network.Receive;
    }

    public void QueueConnect()
        => mainThreadQueue.Enqueue(new Action(Connect));

    public void QueueOnMainThread(Action action)
        => mainThreadQueue.Enqueue(action);

    public void Connect()
    {
        RequestConnect();
    }

    public void OnConnected()
        => componentHost.OnConnected();

    public void Disconnect()
    {
        pendingConnect = false;
        DisconnectCore();
    }

    private void DisconnectCore()
    {
        if (connectionState is ConnectingState)
        {
            StatusComponent.ShowStatusMessage(ConnectionStatus.Cancelled);
            BeginDisconnect();
        }
        else if (connectionState is ConnectedState)
        {
            StatusComponent.ShowStatusMessage(ConnectionStatus.Disconnected);
            BeginDisconnect();
        }
    }

    public void DisconnectByException(Exception exception)
    {
        pendingConnect = false;
        StatusComponent.ShowStatusMessage(ConnectionStatus.DisconnectedWithLocalReason(exception.Message));
        BeginDisconnect();
    }

    public void OnDisconnected()
        => BeginDisconnect();

    public void Update()
    {
        try
        {
            while (mainThreadQueue.TryDequeue(out var item))
                item();

            ObserveConnectionState();

            requestAdapter.Update();

            StatusComponent.Update();

            if (connectionState is not ConnectedState connected)
                return;

            MiaoNetSession session = connected.Session;

            while (mainThreadQueue.TryDequeue(out var item))
                item();

            // A handler may disconnect or replace the session; packets captured from the
            // old session must not be dispatched into the new state.
            while (ReferenceEquals(connectionState, connected) && session.TryReadPacket(out EnvelopedPacket frame))
                packetProcessor.Dispatch(connected.ClientState, frame);

            if (!ReferenceEquals(connectionState, connected))
                return;

            frameBuffer.Consume(connected.ClientState);

            if (!ReferenceEquals(connectionState, connected))
                return;

            componentHost.Update();
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNet, "Exception occurred while updating.");
            Logger.LogDetailed(e, LT.MiaoNet);
            DisconnectByException(e);
        }
    }

    private void OnInitialized(ConnectingState connecting, MiaoNetSession session)
    {
        PacketClientInitial packetClientInitial = session.Initial;
#if USE_CELEMIAO_AUTH
        MiaoNetModule.Settings.LastName = packetClientInitial.SelfPlayerInfo.Name;
        byte[]? refreshedAuthenticationData = session.HandshakeAck.AuthenticationData;
        if (refreshedAuthenticationData is not null)
        {
            MiaoNetModule.Settings.TokenData = refreshedAuthenticationData;
            Logger.Info(LT.MiaoNetConnection, "Server sent new auth data, accepted.");
        }
        ClientRC.AuthenticationCode = null;
#endif
        ConnectedState connected = new(
            connecting.Lifetime,
            session,
            new ClientState(packetClientInitial, connecting.ShowAvatar)
        );
        connectionState = connected;
        ClientInitialized?.Invoke(connected.ClientState);
        if (!ReferenceEquals(connectionState, connected))
            return;
        StatusComponent.ShowStatusMessage(ConnectionStatus.Connected);
        foreach (var line in packetClientInitial.JoinMessage.EnumerateLines())
            ChatComponent.AddLocalChat(MiaoNetChatText.CreateAnnouncement(line.ToString()));
        if (!ReferenceEquals(connectionState, connected))
            return;
        OnConnected();
        if (!ReferenceEquals(connectionState, connected))
            return;
        StartAvatarLoads(connected, packetClientInitial);
        network.Connect(connecting.Protocols, packetClientInitial, connected.ClientState, session.TryQueuePacket);
    }

    private void StartAvatarLoads(ConnectedState connected, PacketClientInitial packetClientInitial)
    {
        if (!connected.ClientState.ShowAvatar)
            return;

        Action<Action> postIfCurrent = action => QueueOnMainThread(() =>
        {
            if (ReferenceEquals(connected, connectionState))
                action();
        });

        foreach (var p in packetClientInitial.Players)
            avatarLoader.Load(p.PlayerID, p.PlayerInfo, postIfCurrent);
        avatarLoader.Load(packetClientInitial.PlayerID, packetClientInitial.SelfPlayerInfo, postIfCurrent);
    }

    private void LoadAvatarFor(OnlinePlayer player)
    {
        ClientState? state = ClientState;
        if (state is null || !state.ShowAvatar)
            return;

        avatarLoader.Load(
            player.ID,
            player.Info,
            action => QueueOnMainThread(() =>
            {
                // A player who left within this session must not get a late registration.
                if (ReferenceEquals(state, ClientState)
                    && state.TryGetPlayerOrSelf(player.ID, out _))
                    action();
            })
        );
    }

    public void Render()
    {
        BeginRender();
        try
        {
            if (HasConnection)
                componentHost.RenderConnected();
            componentHost.RenderStatus();
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNet, "Exception occurred while rendering.");
            Logger.LogDetailed(e, LT.MiaoNet);
            DisconnectByException(e);
        }
        finally
        {
            EndRender();
        }
    }

    public static void BeginRender()
    {
        Draw.SpriteBatch.Begin(
            SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.LinearClamp,
            DepthStencilState.None,
            RasterizerState.CullNone,
            null,
            Engine.ScreenMatrix
        );
    }

    public static void EndRender()
    {
        Draw.SpriteBatch.End();
    }

    public void QueuePacket(IContextualPacket packet)
        => QueuePacket(default, packet);

    public void QueuePacket(PacketEnvelope envelope, IContextualPacket packet)
    {
        SafeGuard.Assert(connectionState is ConnectedState);
        ((ConnectedState)connectionState).Session.TryQueuePacket(envelope, packet);
    }

    /// <summary>
    /// Sends a request over the live session. The completion callback runs once on the game
    /// main thread, from Update or during disconnection. A connection that becomes unavailable
    /// before delivery produces ConnectionEnded, even if its response has already arrived.
    /// </summary>
    public void Request<TResponse>(
        IPacketRequest<TResponse> request,
        Action<RequestResult<TResponse>> onCompleted
    ) where TResponse : IPacketResponse
    {
        SafeGuard.Assert(connectionState is ConnectedState);
        ConnectedState connected = (ConnectedState)connectionState;
        Task<RequestResult<TResponse>> task = connected.Session.RequestAsync(
            request,
            DefaultRequestTimeout,
            CancellationToken.None
        );
        requestAdapter.Track(
            task,
            () => ReferenceEquals(connected, connectionState),
            onCompleted
        );
    }

    public void Response<TResponse>(PacketEnvelope requestEnvelope, TResponse response)
        where TResponse : IPacketResponse
    {
        SafeGuard.Assert(connectionState is ConnectedState);
        ((ConnectedState)connectionState).Session.TryRespond(requestEnvelope, response);
    }
}
