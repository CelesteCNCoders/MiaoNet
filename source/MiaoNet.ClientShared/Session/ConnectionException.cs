using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

public enum ConnectionFailureKind
{
    Unexpected,
    TimedOut,
    VersionMismatch,
    AuthenticationFailed,
    InvalidInitialData,
}

public sealed class ConnectionException : Exception
{
    public ConnectionEstablishStage Stage { get; }

    public ConnectionFailureKind FailureKind { get; init; } = ConnectionFailureKind.Unexpected;

    /// <summary>Server-side authentication outcome, when the failure came from the handshake.</summary>
    public AuthenticationResultType? AuthenticationResult { get; init; }

    /// <summary>Server-provided denied reason, when available.</summary>
    public string? DeniedReason { get; init; }

    /// <summary>The version the server requires, when the failure came from the version check.</summary>
    public Version? RemoteVersion { get; init; }

    public ConnectionException(ConnectionEstablishStage stage, string message, Exception? innerException = null)
        : base(message, innerException)
        => Stage = stage;
}
