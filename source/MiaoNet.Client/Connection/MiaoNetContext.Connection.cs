using System.Text;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

partial class MiaoNetContext
{
    private abstract class ConnectionState
    {
        protected ConnectionState(MiaoNetSessionLifetime lifetime) => Lifetime = lifetime;

        public MiaoNetSessionLifetime Lifetime { get; }
    }

    private sealed class ConnectingState : ConnectionState
    {
        public ConnectingState(MiaoNetSessionLifetime lifetime, bool showAvatar) : base(lifetime)
            => ShowAvatar = showAvatar;

        public bool ShowAvatar { get; }
        public ConnectionEstablishStage? DisplayedStage { get; set; }
    }

    private sealed class ConnectedState : ConnectionState
    {
        public ConnectedState(MiaoNetSessionLifetime lifetime, MiaoNetSession session, ClientState clientState)
            : base(lifetime)
        {
            Session = session;
            ClientState = clientState;
        }

        public MiaoNetSession Session { get; }
        public ClientState ClientState { get; }
    }

    private sealed class DisconnectingState : ConnectionState
    {
        public DisconnectingState(MiaoNetSessionLifetime lifetime) : base(lifetime) { }

        public bool PendingConnect { get; set; }
    }

    private void RequestConnect()
    {
        if (connectionState is ConnectingState or ConnectedState)
            return;
        if (connectionState is DisconnectingState disconnecting)
        {
            // The previous connection has not been fully released yet; remember the intent
            // so it can start right after the state becomes idle again.
            disconnecting.PendingConnect = true;
            return;
        }

        var settings = MiaoNetModule.Settings;
        var language = GameLanguage.GetLanguageCode(Dialog.Language.Id);
#if USE_CELEMIAO_AUTH
        string? authenticationCode = ClientRC.AuthenticationCode;
        byte[]? tokenData = settings.TokenData;
        if (authenticationCode is null && (tokenData is null || tokenData.Length == 0))
        {
            StatusComponent.ShowStatusMessage(Dialog.Get("miaonet_connection_status_no_token"));
            return;
        }
        byte[] authenticationData = authenticationCode is not null
            ? Encoding.UTF8.GetBytes(authenticationCode)
            : tokenData!.ToArray();
        HandshakeData handshakeData = new(language, authenticationCode is not null, authenticationData, []);
#else
        string? name = settings.Name;
        if (string.IsNullOrEmpty(name))
        {
            StatusComponent.ShowStatusMessage(Dialog.Get("miaonet_connection_status_no_name"));
            return;
        }
        if (!NameValidator.IsValid(name))
        {
            StatusComponent.ShowStatusMessage(ConnectionStatus.InvalidPlayerName);
            return;
        }
        var color = settings.Color is null ? Color.White : Calc.HexToColor(settings.Color);
        PlayerInfo playerInfo = new(-1, name, settings.Prefix ?? "", settings.AvatarUrl ?? "", color);
        HandshakeData handshakeData = new(language, false, RefBinarySerialization.Serialize(playerInfo), []);
#endif
        ClientConnectionOptions options = new(
            TargetServer,
            TargetPort,
            handshakeData,
            CheckRevocation: !settings.IgnoreCertRevocationStatus,
            ClientConnectionOptions.DefaultConnectTimeout,
            ClientConnectionOptions.DefaultIdleTimeout
        );
        connectionState = new ConnectingState(MiaoNetSessionLifetime.Start(options), settings.ShowAvatar);
        StatusComponent.ShowStatusMessage(ConnectionStatus.Connecting, true);
    }

    private void BeginDisconnect()
    {
        if (connectionState is null or DisconnectingState)
            return;

        connectionState.Lifetime.RequestClose();
        EndGameConnection(connectionState.Lifetime);
    }

    private void CancelPendingConnect()
    {
        if (connectionState is DisconnectingState disconnecting)
            disconnecting.PendingConnect = false;
    }

    private void EndGameConnection(MiaoNetSessionLifetime lifetime)
    {
        // Callbacks may request a reconnect. Defer it until both game cleanup and network release finish.
        connectionState = new DisconnectingState(lifetime);
        CleanupGameConnection();
        TryCompleteDisconnect();
    }

    private void TryCompleteDisconnect()
    {
        if (connectionState is not DisconnectingState disconnecting || !disconnecting.Lifetime.Completion.IsCompleted)
            return;

        connectionState = null;

        if (disconnecting.PendingConnect)
            Connect();
    }

    private void ObserveConnectionState()
    {
        switch (connectionState)
        {
        case ConnectingState connecting when connecting.Lifetime.Established.IsCompleted:
            CompleteEstablish(connecting);
            break;
        case ConnectingState connecting:
            UpdateEstablishProgress(connecting);
            break;
        case ConnectedState connected when connected.Lifetime.Completion.IsCompleted:
            CompleteSession(connected);
            break;
        case DisconnectingState:
            TryCompleteDisconnect();
            break;
        }
    }

    private void UpdateEstablishProgress(ConnectingState connecting)
    {
        ConnectionEstablishStage? stage = connecting.Lifetime.Stage;
        if (stage is null || connecting.DisplayedStage == stage)
            return;

        connecting.DisplayedStage = stage;
        StatusComponent.ShowStatusMessage(ConnectionStatus.DescribeEstablishProgress(stage.Value), true);
    }

    private void CompleteEstablish(ConnectingState connecting)
    {
        MiaoNetSession session;
        try
        {
            session = connecting.Lifetime.Established.GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
#if USE_CELEMIAO_AUTH
            if (e is ConnectionException { AuthenticationResult: AuthenticationResultType.InvalidTokenData })
                ClientRC.AuthenticationCode = null;
#endif
            Logger.Error(LT.MiaoNetConnection, "Connection establishment failed.");
            Logger.LogDetailed(e, LT.MiaoNetConnection);
            StatusComponent.ShowStatusMessage(ConnectionStatus.DescribeEstablishFailure(e));
            EndGameConnection(connecting.Lifetime);
            return;
        }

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
        OnEstablished(connected);
    }

    private void CompleteSession(ConnectedState connected)
    {
        ConnectionEndInfo end = connected.Lifetime.Completion.Result;
        if (end.Kind == ConnectionEndKind.RemoteDisconnect)
            Logger.Info(LT.MiaoNetConnection, $"Received a disconnect packet: reason {end.RemoteReason}, message \"{end.Message}\".");

        if (end.Kind == ConnectionEndKind.Error && end.Error is not null)
        {
            Logger.Error(LT.MiaoNetConnection, "Connection session failed.");
            Logger.LogDetailed(end.Error, LT.MiaoNetConnection);
        }

        StatusComponent.ShowStatusMessage(ConnectionStatus.DescribeEnd(end));
        EndGameConnection(connected.Lifetime);
    }
}