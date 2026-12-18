using System.Buffers;
using System.Buffers.Binary;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography.X509Certificates;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

/// <summary>
/// One established transport channel: the socket, the TLS stream, framing and the pooled
/// string table. It carries no session policy; the session decides when to read, write and
/// tear down. Every member except <see cref="Abort"/> and <see cref="Dispose"/> is used by
/// the session thread only.
/// </summary>
internal sealed class MiaoServerConnection : IDisposable, IPacketSerializationContext
{
    private static readonly ArrayPool<byte> pool = ArrayPool<byte>.Shared;

    private readonly Socket socket;
    private readonly SslStream sslStream;
    private readonly ByteArrayBufferWriter sendBuffer = new(512);
    private readonly PooledStringManager pooledStringManager = new(KnownPooledStrings.All);

    PooledStringManager IPacketSerializationContext.PooledStringManager => pooledStringManager;

    private MiaoServerConnection(Socket socket, SslStream sslStream)
    {
        this.socket = socket;
        this.sslStream = sslStream;
    }

    internal static async Task<MiaoServerConnection> ConnectAsync(
        EndPoint endPoint,
        string hostName,
        bool revocationCheck,
        CancellationToken token,
        Action<ConnectionEstablishStage>? stageChanged = null
    )
    {
        Socket? socket = null;
        NetworkStream? networkStream = null;
        SslStream? sslStream = null;
#if USE_LOCALHOST_PFX
        Stream? certStream = null;
        X509Certificate2? localCertificate = null;
#endif
        bool ownershipTransferred = false;
        try
        {
            socket = new(SocketType.Stream, ProtocolType.Tcp);
            socket.NoDelay = true;

            await socket.ConnectAsync(endPoint, token);
            networkStream = new NetworkStream(socket);
            await networkStream.WriteAsync(Connection.HandshakeHead, token);
            stageChanged?.Invoke(ConnectionEstablishStage.Tls);

            // on android this callback is invoked from java (SslStream.JavaProxy), and exceptions
            // thrown across that boundary get swallowed there, so just remember the reason and
            // return false, then throw it once we are back on the managed stack below
            MiaoSslException? sslFailure = null;

#if !USE_LOCALHOST_PFX
            sslStream = new SslStream(networkStream, false, (sender, certificate, chain, errors) =>
            {
                if (errors != SslPolicyErrors.None)
                {
                    X509ChainStatusFlags chainStatusFlags = X509ChainStatusFlags.NoError;
                    if (chain != null)
                    {
                        X509ChainStatus[] chainStatus = chain.ChainStatus;
                        for (int i = 0; i < chainStatus.Length; i++)
                            chainStatusFlags |= (chainStatus[i]).Status;
                    }
                    sslFailure = new MiaoSslException(errors, chainStatusFlags);
                    return false;
                }
                return true;
            });
#else
            certStream = typeof(MiaoServerConnection).Assembly.GetManifestResourceStream("localhost.pfx")!;
            byte[] certRawData = new byte[certStream.Length];
            certStream.ReadExactly(certRawData, 0, certRawData.Length);
#if NET9_0_OR_GREATER
            localCertificate = X509CertificateLoader.LoadPkcs12(certRawData, null);
#else
            localCertificate = new X509Certificate2(certRawData);
#endif
            sslStream = new SslStream(networkStream, false, (sender, certificate, chain, errors) =>
            {
                if (certificate == null) return false;
                using var remote = new X509Certificate2(certificate);
                return string.Equals(remote.Thumbprint, localCertificate.Thumbprint, StringComparison.OrdinalIgnoreCase);
            });
#endif
            SslClientAuthenticationOptions options = new()
            {
                TargetHost = hostName,
                EnabledSslProtocols = Connection.AllowedSslProtocols,
                CertificateRevocationCheckMode = revocationCheck
                    ? X509RevocationMode.Online
                    : X509RevocationMode.NoCheck
            };

            try
            {
                await sslStream.AuthenticateAsClientAsync(options, token);
            }
            catch (Exception) when (sslFailure is not null)
            {
                // on android what lands here is an AuthenticationException, the real reason is in sslFailure
                ExceptionDispatchInfo.Capture(sslFailure).Throw();
            }

            MiaoServerConnection transport = new(socket, sslStream);
            ownershipTransferred = true;
            return transport;
        }
        finally
        {
            if (!ownershipTransferred)
            {
                sslStream?.Dispose();
                if (sslStream is null)
                    networkStream?.Dispose();
                socket?.Dispose();
            }
#if USE_LOCALHOST_PFX
            localCertificate?.Dispose();
            certStream?.Dispose();
#endif
        }
    }

    internal async Task<Version?> CheckVersionAsync(Version clientVersion, CancellationToken token)
    {
        ushort major = (ushort)clientVersion.Major;
        ushort minor = (ushort)clientVersion.Minor;
        ushort build = (ushort)clientVersion.Build;

        const int VersionLength = 3 * sizeof(ushort);
        var buffer = pool.Rent(VersionLength);
        try
        {
            var memory = buffer.AsMemory(0, VersionLength);
            var span = memory.Span;
            BinaryPrimitives.WriteUInt16LittleEndian(span[0..2], major);
            BinaryPrimitives.WriteUInt16LittleEndian(span[2..4], minor);
            BinaryPrimitives.WriteUInt16LittleEndian(span[4..6], build);
            await sslStream.WriteAsync(memory, token);
        }
        finally
        {
            pool.Return(buffer);
        }

        buffer = pool.Rent(VersionLength + 1);
        try
        {
            var memory = buffer.AsMemory(0, VersionLength + 1);
            await sslStream.ReadExactlyAsync(memory[0..1], token);
            bool passed = memory.Span[0] != 0;
            if (!passed)
            {
                await sslStream.ReadExactlyAsync(memory[1..(VersionLength + 1)], token);
                var span = memory.Span;
                ushort majorServer = BinaryPrimitives.ReadUInt16LittleEndian(span[1..3]);
                ushort minorServer = BinaryPrimitives.ReadUInt16LittleEndian(span[3..5]);
                ushort buildServer = BinaryPrimitives.ReadUInt16LittleEndian(span[5..7]);
                return new(majorServer, minorServer, buildServer);
            }
            else
            {
                return null;
            }
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    internal async Task<HandshakeAckData> HandshakeAsync(HandshakeData handshakeData, CancellationToken token)
    {
        {
            ByteArrayBufferWriter frame = new(64);
            PacketFraming.WriteSizePrefixed(frame, handshakeData);
            await sslStream.WriteAsync(frame.WrittenMemory, token);
        }

        {
            ushort size;
            var buffer = pool.Rent(sizeof(ushort));
            try
            {
                var memory = buffer.AsMemory(0, sizeof(ushort));
                await sslStream.ReadExactlyAsync(memory, token);
                size = BinaryPrimitives.ReadUInt16LittleEndian(memory.Span);
            }
            finally
            {
                pool.Return(buffer);
            }

            buffer = pool.Rent(size);
            try
            {
                var memory = buffer.AsMemory(0, size);
                await sslStream.ReadExactlyAsync(memory, token);

                return RefBinarySerialization.Deserialize<HandshakeAckData>(memory.Span);
            }
            finally
            {
                pool.Return(buffer);
            }
        }
    }

    internal ValueTask<EnvelopedPacket?> ReadAsync(Memory<byte> headerBuffer, CancellationToken token)
        => PacketFraming.ReadPacketAsync(sslStream, headerBuffer, this, token);

    internal async ValueTask WritePacketAsync(EnvelopedPacket packet, CancellationToken token)
    {
        sendBuffer.Clear();
        PacketFraming.WritePacket(sendBuffer, packet.Envelope, packet.Packet, this);
        await sslStream.WriteAsync(sendBuffer.WrittenMemory, token);
    }

    /// <summary>
    /// Interrupts pending I/O. Cancellation alone does not reliably break a blocked TLS read
    /// on every platform, so the socket is shut down as well. Both failures below mean the
    /// socket is already unusable, which is the state this method exists to produce.
    /// </summary>
    internal void Abort()
    {
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (SocketException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        try
        {
            sslStream.Dispose();
        }
        finally
        {
            socket.Dispose();
        }
    }
}
