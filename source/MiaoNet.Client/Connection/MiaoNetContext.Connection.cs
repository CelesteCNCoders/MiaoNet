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

    private void EndGameConnection(MiaoNetSessionLifetime lifetime)
    {
        // Callbacks may request a reconnect. Defer it until both game cleanup and network release finish.
        connectionState = new DisconnectingState(lifetime);

        List<CleanupStep> cleanupSteps =
        [
            new("complete disconnected requests", requestAdapter.Disconnect),
            new("clear frame queues", frameBuffer.Clear),
        ];
        cleanupSteps.AddRange(componentHost.DisconnectSteps());

        List<CleanupFailure> failures = [.. BestEffortCleanup.Run(cleanupSteps, [])];

        foreach (CleanupFailure failure in failures)
        {
            Logger.Error(LT.MiaoNet, $"Failed to {failure.StepName}.");
            Logger.LogDetailed(failure.Exception, LT.MiaoNet);
        }

        hasComponentFocus = false;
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
            StatusComponent.ShowStatusMessage(ConnectionStatus.DescribeEstablishFailure(e));
            EndGameConnection(connecting.Lifetime);
            return;
        }

        OnInitialized(connecting, session);
    }

    private void CompleteSession(ConnectedState connected)
    {
        ConnectionEndInfo end = connected.Lifetime.Completion.Result;
        if (end.Kind == ConnectionEndKind.RemoteDisconnect)
            Logger.Info(LT.MiaoNetConnection, $"Received a disconnect packet: reason {end.RemoteReason}, message \"{end.Message}\".");

        StatusComponent.ShowStatusMessage(ConnectionStatus.DescribeEnd(end));
        EndGameConnection(connected.Lifetime);
    }
}