using System.Buffers;
using System.Buffers.Binary;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerHandshakeHandler
{
    private static readonly ArrayPool<byte> pool = ArrayPool<byte>.Shared;

    private readonly ILogger<ServerHandshakeHandler> logger;
    private readonly IMiaoAuthenticator authenticator;
    private readonly AuthIDReservationRegistry authIdReservations;

    public ServerHandshakeHandler(
        ILogger<ServerHandshakeHandler> logger,
        IMiaoAuthenticator authenticator,
        AuthIDReservationRegistry authIdReservations
    )
    {
        this.logger = logger;
        this.authenticator = authenticator;
        this.authIdReservations = authIdReservations;
    }

    public async Task<HandshakeResult?> HandleAsync(INetworkConnection networkConnection, CancellationToken token)
    {
        (Version clientVersion, bool versionPassed) = await DoVersionCheckAsync(networkConnection, token);
        if (!versionPassed)
        {
            networkConnection.Shutdown();
            networkConnection.Dispose();
            return null;
        }

        HandshakeResult? handshakeResult = await DoHandshakeAsync(networkConnection, clientVersion, token);
        if (handshakeResult is null)
        {
            networkConnection.Shutdown();
            networkConnection.Dispose();
        }
        return handshakeResult;
    }

    private async Task<(Version version, bool passed)> DoVersionCheckAsync(INetworkConnection networkConnection, CancellationToken token)
    {
        var stream = networkConnection.Stream;

        var version = Connection.Version;
        ushort major = (ushort)version.Major, minor = (ushort)version.Minor, build = (ushort)version.Build;
        ushort majorClient, minorClient, buildClient;

        const int VersionLength = 3 * sizeof(ushort);
        byte[] buffer = pool.Rent(VersionLength);
        bool passed;
        try
        {
            var memory = buffer.AsMemory(0, VersionLength);

            await stream.ReadExactlyAsync(memory, token);
            var span = memory.Span;
            majorClient = BinaryPrimitives.ReadUInt16LittleEndian(span[0..2]);
            minorClient = BinaryPrimitives.ReadUInt16LittleEndian(span[2..4]);
            buildClient = BinaryPrimitives.ReadUInt16LittleEndian(span[4..6]);

            Version clientVersion = new(majorClient, minorClient, buildClient);
            passed = Connection.IsVersionCompatible(clientVersion, version);
        }
        finally
        {
            pool.Return(buffer);
        }

        buffer = pool.Rent(1 + VersionLength);
        try
        {
            var memory = buffer.AsMemory(0, 1 + VersionLength);
            var span = memory.Span;
            if (!passed)
            {
                span[0] = 0;
                BinaryPrimitives.WriteUInt16LittleEndian(span[1..3], major);
                BinaryPrimitives.WriteUInt16LittleEndian(span[3..5], minor);
                BinaryPrimitives.WriteUInt16LittleEndian(span[5..7], build);
                logger.LogInformation(
                    AppEvents.Connection,
                    "{addr} version {v1}.{v2}.{v3} does not match the server version.",
                    networkConnection.RemoteAddress, majorClient, minorClient, buildClient
                );
                await stream.WriteAsync(memory[0..(1 + VersionLength)], token);
                return (new Version(majorClient, minorClient, buildClient), false);
            }
            else
            {
                span[0] = 1;
                await stream.WriteAsync(memory[0..1], token);
                return (new Version(majorClient, minorClient, buildClient), true);
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    private async Task<HandshakeResult?> DoHandshakeAsync(
        INetworkConnection networkConnection,
        Version clientVersion,
        CancellationToken token
    )
    {
        var stream = networkConnection.Stream;
        ushort size;

        var buffer = pool.Rent(sizeof(ushort));
        try
        {
            var memory = buffer.AsMemory(0, sizeof(ushort));
            await stream.ReadExactlyAsync(memory, token);
            size = BinaryPrimitives.ReadUInt16LittleEndian(memory.Span);
        }
        finally
        {
            pool.Return(buffer);
        }

        HandshakeData handshakeData;
        buffer = pool.Rent(size);
        try
        {
            var memory = buffer.AsMemory(0, size);
            await stream.ReadExactlyAsync(memory, token);
            handshakeData = RefBinarySerialization.Deserialize<HandshakeData>(memory.Span);
        }
        finally
        {
            pool.Return(buffer);
        }

        logger.LogInformation(
            AppEvents.Connection,
            "{addr} is connecting with client \"{clientName}\" version {clientVersion}.",
            networkConnection.RemoteAddress,
            handshakeData.ClientName,
            clientVersion
        );

        AuthenticationResult authResult;
        using (logger.BeginScope("connection {addr}", networkConnection.RemoteAddress))
        {
            authResult = await authenticator.AuthenticateAsync(
                handshakeData.AuthenticationData,
                handshakeData.IsAuthorize,
                token
            );
        }

        if (!authResult.IsFailed && !NameValidator.IsValid(authResult.PlayerInfo.Name))
        {
            logger.LogWarning(
                AppEvents.Auth,
                "{addr} provided an invalid player name: {name}.",
                networkConnection.RemoteAddress,
                authResult.PlayerInfo.Name
            );
            authResult = AuthenticationResult.InvalidPlayerName;
        }

        int? reservedAuthID = null;
        if (!authResult.IsFailed && authResult.HasUniqueAuthID)
        {
            int authId = authResult.PlayerInfo.AuthID;
            if (authIdReservations.TryReserve(authId))
                reservedAuthID = authId;
            else
                authResult = AuthenticationResult.AlreadyLoggedIn;
        }

        if (authResult.IsFailed)
        {
            logger.LogInformation(
                AppEvents.Auth,
                "{addr} failed to authenticate: {result}.",
                networkConnection.RemoteAddress,
                authResult.Type
            );
        }

        try
        {
            HandshakeAckData ack = new(authResult.Type, authResult.TokenData, authResult.SuspendMessage);
            ByteArrayBufferWriter frame = new(32);
            PacketFraming.WriteSizePrefixed(frame, ack);
            await stream.WriteAsync(frame.WrittenMemory, token);

            return authResult.IsFailed
                ? null
                : new HandshakeResult(authResult.PlayerInfo, handshakeData, ack) { ReservedAuthID = reservedAuthID };
        }
        catch
        {
            if (reservedAuthID is int id)
                authIdReservations.Release(id);
            throw;
        }
    }
}
