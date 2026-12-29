using System.Globalization;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace Celeste.Mod.MiaoNet;

#pragma warning disable CA1305

public static class ConnectionStatus
{
    private const string Base = "miaonet_connection_status_";

    public static string Connecting => Dialog.Get($"{Base}connecting");

    public static string ConnectingTcp => Dialog.Get($"{Base}tcp");

    public static string ConnectingTls => Dialog.Get($"{Base}tls");

    public static string CheckingVersion => Dialog.Get($"{Base}version_check");

    public static string VersionNotMatch(Version local, Version remote)
        => PFormat.Format(Dialog.Get($"{Base}version_not_match"), local.ToString(3), remote.ToString(3));

    public static string Authenticating => Dialog.Get($"{Base}authenticating");

    public static string WaitingInitialData => Dialog.Get($"{Base}initializing");

    public static string DisconnectedExceptionally => Dialog.Get($"{Base}disconnected_exceptionally");

    public static string Connected => Dialog.Get($"{Base}connected");

    public static string Disconnected => Dialog.Get($"{Base}disconnected");

    public static string Cancelled => Dialog.Get($"{Base}cancelled");

    public static string InvalidTokenData => Dialog.Get($"{Base}invalid_token_data");

    public static string Suspended(string? message)
        => string.IsNullOrWhiteSpace(message)
            ? Dialog.Get($"{Base}suspended")
            : PFormat.Format(Dialog.Get($"{Base}suspended_with_message"), message);

    public static string InternalServerError => Dialog.Get($"{Base}internal_server_error");

    public static string InvalidPlayerName => Dialog.Get($"{Base}invalid_player_name");

    public static string AlreadyLoggedIn => Dialog.Get($"{Base}already_logged_in");

    public static string ConnectionAttemptTimedOut => Dialog.Get($"{Base}connect_timeout");

    public static string ConnectionIdleTimedOut => Dialog.Get($"{Base}idle_timeout");

    public static string ConnectFailedWithReason(string reason)
        => PFormat.Format(Dialog.Get($"{Base}connect_failed_with_reason"), reason);

    public static string ConnectionSslError(SslPolicyErrors sslPolicyErrors, X509ChainStatusFlags x509ChainStatusFlags)
        => PFormat.Format(Dialog.Get($"{Base}ssl_error"), sslPolicyErrors, x509ChainStatusFlags);

    public static string ConnectionSslRevocationCheckFailed
        => Dialog.Get($"{Base}revocation_check_failed");

    public static string DisconnectedWithReason(string reason)
        => PFormat.Format(Dialog.Get($"{Base}disconnected_exceptionally_with_reason"), reason);

    public static string DisconnectedWithLocalReason(string reason)
        => PFormat.Format(Dialog.Get($"{Base}disconnected_locally_exceptionally_with_reason"), reason);

    public static string Kicked(string reason)
        => PFormat.Format(Dialog.Get($"{Base}kicked"), reason);

    public static string DescribeEstablishProgress(ConnectionEstablishStage stage)
        => stage switch
        {
            ConnectionEstablishStage.Tcp => ConnectingTcp,
            ConnectionEstablishStage.Tls => ConnectingTls,
            ConnectionEstablishStage.VersionCheck => CheckingVersion,
            ConnectionEstablishStage.Authenticating => Authenticating,
            ConnectionEstablishStage.Initializing => WaitingInitialData,
            _ => Connecting,
        };

    public static string DescribeEnd(ConnectionEndInfo end)
        => end.Kind switch
        {
            ConnectionEndKind.RemoteDisconnect when end.RemoteReason is DisconnectReason.Kicked && end.Message is not null
                => Kicked(end.Message),
            ConnectionEndKind.RemoteDisconnect when end.Message is not null
                => end.Message,
            ConnectionEndKind.RemoteDisconnect
                => Disconnected,
            ConnectionEndKind.IdleTimeout
                => ConnectionIdleTimedOut,
            ConnectionEndKind.Error when end.Error is not null
                => DisconnectedWithReason(end.Error.Message),
            _ => Disconnected,
        };

    public static string DescribeEstablishFailure(Exception exception)
    {
        if (exception is ConnectionException connectionException)
        {
            return connectionException.FailureKind switch
            {
                ConnectionFailureKind.TimedOut => ConnectionAttemptTimedOut,
                ConnectionFailureKind.VersionMismatch when connectionException.RemoteVersion is not null
                    => VersionNotMatch(Connection.Version, connectionException.RemoteVersion),
                ConnectionFailureKind.AuthenticationFailed
                    => connectionException.AuthenticationResult switch
                    {
                        AuthenticationResultType.InvalidTokenData or AuthenticationResultType.LoginExpired
                            => InvalidTokenData,
                        AuthenticationResultType.InternalServerError => InternalServerError,
                        AuthenticationResultType.InvalidPlayerName => InvalidPlayerName,
                        AuthenticationResultType.Suspended => Suspended(connectionException.DeniedReason),
                        AuthenticationResultType.AlreadyLoggedIn => AlreadyLoggedIn,
                        _ => DisconnectedExceptionally,
                    },
                ConnectionFailureKind.InvalidInitialData => DisconnectedExceptionally,
                ConnectionFailureKind.Unexpected => DescribeUnexpectedEstablishFailure(connectionException),
                _ => throw new ArgumentOutOfRangeException(nameof(connectionException.FailureKind)),
            };
        }

        if (exception is MiaoSslException sslException)
        {
            if (sslException.X509ChainStatusFlags.HasFlag(X509ChainStatusFlags.RevocationStatusUnknown)
                || sslException.X509ChainStatusFlags.HasFlag(X509ChainStatusFlags.OfflineRevocation))
                return ConnectionSslRevocationCheckFailed;

            return ConnectionSslError(
                sslException.SslPolicyErrors,
                sslException.X509ChainStatusFlags
            );
        }

        return DisconnectedWithReason(exception.Message);
    }

    private static string DescribeUnexpectedEstablishFailure(ConnectionException exception)
        => exception.Stage switch
        {
            ConnectionEstablishStage.Tls when exception.InnerException is not null
                => DescribeEstablishFailure(exception.InnerException),
            ConnectionEstablishStage.Tcp
                => ConnectFailedWithReason(exception.Message),
            _ => DisconnectedExceptionally,
        };
}
