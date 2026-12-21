using System.Security.Cryptography.X509Certificates;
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
        public ConnectingState(MiaoNetSessionLifetime lifetime, bool showAvatar, ModProtocolSnapshot protocols) : base(lifetime)
        {
            ShowAvatar = showAvatar;
            Protocols = protocols;
        }

        public ModProtocolSnapshot Protocols { get; }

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
    }

    private void RequestConnect()
    {
        if (connectionState is ConnectingState or ConnectedState)
            return;
        if (connectionState is DisconnectingState)
        {
            // The previous connection has not been fully released yet; remember the intent
            // so it can start right after the state becomes idle again.
            pendingConnect = true;
            return;
        }
        pendingConnect = false;

        var settings = MiaoNetModule.Settings;
        var language = GameLanguage.GetLanguageCode(Dialog.Language.Id);
        ModProtocolSnapshot protocols = network.CreateSnapshot();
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
        HandshakeData handshakeData = new(language, authenticationCode is not null, authenticationData, protocols.Protocols);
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
        HandshakeData handshakeData = new(language, false, RefBinarySerialization.Serialize(playerInfo), protocols.Protocols);
#endif
        ClientConnectionOptions options = new(
            TargetServer,
            TargetPort,
            handshakeData,
            CheckRevocation: !settings.IgnoreCertRevocationStatus,
            ClientConnectionOptions.DefaultConnectTimeout,
            ClientConnectionOptions.DefaultIdleTimeout
        );
        connectionState = new ConnectingState(MiaoNetSessionLifetime.Start(options), settings.ShowAvatar, protocols);
        StatusComponent.ShowStatusMessage(ConnectionStatus.Connecting, true);
    }

    internal void OnProtocolsChanged()
    {
        pendingConnect = false;
        if (connectionState is ConnectingState or ConnectedState)
        {
            StatusComponent.ShowStatusMessage(Dialog.Get("miaonet_connection_status_mods_changed"));
            BeginDisconnect();
        }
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
            new("disconnect mod protocols", network.Disconnect),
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

        if (pendingConnect)
        {
            pendingConnect = false;
            Connect();
        }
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
        StatusComponent.ShowStatusMessage(DescribeEstablishProgress(stage.Value), true);
    }

    private static string DescribeEstablishProgress(ConnectionEstablishStage stage)
        => stage switch
        {
            ConnectionEstablishStage.Tcp => ConnectionStatus.ConnectingTcp,
            ConnectionEstablishStage.Tls => ConnectionStatus.ConnectingTls,
            ConnectionEstablishStage.VersionCheck => ConnectionStatus.CheckingVersion,
            ConnectionEstablishStage.Authenticating => ConnectionStatus.Authenticating,
            ConnectionEstablishStage.Initializing => ConnectionStatus.WaitingInitialData,
            _ => ConnectionStatus.Connecting,
        };

    private void CompleteEstablish(ConnectingState connecting)
    {
        MiaoNetSession session;
        try
        {
            session = connecting.Lifetime.Established.GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            Logger.Error(LT.MiaoNetConnection, "Connection establishment failed.");
            Logger.LogDetailed(e, LT.MiaoNetConnection);
            StatusComponent.ShowStatusMessage(DescribeEstablishFailure(e));
            EndGameConnection(connecting.Lifetime);
            return;
        }

        OnInitialized(connecting, session);
    }

    private void CompleteSession(ConnectedState connected)
    {
        ConnectionEnd end = connected.Lifetime.Completion.Result;
        if (end.Kind == ConnectionEndKind.Error && end.Error is not null)
        {
            Logger.Error(LT.MiaoNetConnection, "Connection session failed.");
            Logger.LogDetailed(end.Error, LT.MiaoNetConnection);
        }

        StatusComponent.ShowStatusMessage(DescribeEnd(end));
        EndGameConnection(connected.Lifetime);
    }

    private static string DescribeEnd(ConnectionEnd end)
        => end.Kind switch
        {
            ConnectionEndKind.RemoteDisconnect when end.RemoteReason is DisconnectReason.Kicked && end.Message is not null
                => ConnectionStatus.Kicked(end.Message),
            ConnectionEndKind.RemoteDisconnect when end.Message is not null
                => end.Message,
            ConnectionEndKind.RemoteDisconnect
                => ConnectionStatus.Disconnected,
            ConnectionEndKind.IdleTimeout
                => ConnectionStatus.ConnectionIdleTimedOut,
            ConnectionEndKind.Error when end.Error is not null
                => ConnectionStatus.DisconnectedWithReason(end.Error.Message),
            _ => ConnectionStatus.Disconnected,
        };

    private static string DescribeEstablishFailure(Exception exception)
    {
        if (exception is ConnectionException connectionException)
        {
            return connectionException.FailureKind switch
            {
                ConnectionFailureKind.TimedOut => ConnectionStatus.ConnectionAttemptTimedOut,
                ConnectionFailureKind.VersionMismatch when connectionException.RemoteVersion is not null
                    => ConnectionStatus.VersionNotMatch(Connection.Version, connectionException.RemoteVersion),
                ConnectionFailureKind.AuthenticationFailed
                    => connectionException.AuthenticationResult switch
                    {
                        AuthenticationResultType.InvalidTokenData or AuthenticationResultType.LoginExpired
                            => ConnectionStatus.InvalidTokenData,
                        AuthenticationResultType.InternalServerError => ConnectionStatus.InternalServerError,
                        AuthenticationResultType.InvalidPlayerName => ConnectionStatus.InvalidPlayerName,
                        AuthenticationResultType.Suspended => ConnectionStatus.Suspended(connectionException.DeniedReason),
                        AuthenticationResultType.AlreadyLoggedIn => ConnectionStatus.AlreadyLoggedIn,
                        _ => ConnectionStatus.DisconnectedExceptionally,
                    },
                ConnectionFailureKind.InvalidInitialData => ConnectionStatus.DisconnectedExceptionally,
                ConnectionFailureKind.Unexpected => DescribeUnexpectedEstablishFailure(connectionException),
                _ => throw new ArgumentOutOfRangeException(nameof(connectionException.FailureKind)),
            };
        }

        if (exception is MiaoSslException sslException)
        {
            if (sslException.X509ChainStatusFlags.HasFlag(X509ChainStatusFlags.RevocationStatusUnknown)
                || sslException.X509ChainStatusFlags.HasFlag(X509ChainStatusFlags.OfflineRevocation))
                return ConnectionStatus.ConnectionSslRevocationCheckFailed;

            return ConnectionStatus.ConnectionSslError(
                sslException.SslPolicyErrors,
                sslException.X509ChainStatusFlags
            );
        }

        return ConnectionStatus.DisconnectedWithReason(exception.Message);
    }

    private static string DescribeUnexpectedEstablishFailure(ConnectionException exception)
        => exception.Stage switch
        {
            ConnectionEstablishStage.Tls when exception.InnerException is not null
                => DescribeEstablishFailure(exception.InnerException),
            ConnectionEstablishStage.Tcp
                => ConnectionStatus.ConnectFailedWithReason(exception.Message),
            _ => ConnectionStatus.DisconnectedExceptionally,
        };
}