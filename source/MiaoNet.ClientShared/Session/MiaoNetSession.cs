using System.Runtime.CompilerServices;
using System.Threading.Channels;
using MiaoNet.Shared;

namespace MiaoNet.ClientShared;

/// <summary>Business communication available after <see cref="MiaoNetSessionLifetime.Established"/> succeeds.</summary>
public sealed class MiaoNetSession
{
    private readonly PendingRequestManager pendingRequests = new();
    private readonly Channel<EnvelopedPacket> receiveChannel;
    private readonly Channel<EnvelopedPacket> sendChannel;

    internal MiaoNetSession(
        MiaoServerConnection transport,
        PacketClientInitial initial,
        HandshakeAckData handshakeAck
    )
    {
        Transport = transport;
        Initial = initial;
        HandshakeAck = handshakeAck;

        receiveChannel = Channel.CreateUnbounded<EnvelopedPacket>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });
        sendChannel = Channel.CreateUnbounded<EnvelopedPacket>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
    }

    internal MiaoServerConnection Transport { get; }
    public HandshakeAckData HandshakeAck { get; }
    public PacketClientInitial Initial { get; }

    internal void StopAcceptingWork()
    {
        pendingRequests.CloseAdmission();
        sendChannel.Writer.TryComplete();
    }

    internal void Finish(ConnectionEndInfo end)
    {
        receiveChannel.Writer.TryComplete();
        pendingRequests.FailAll(end);
    }

    private async Task SendPacketsLoopAsync(CancellationToken token)
    {
        try
        {
            await foreach (EnvelopedPacket packet in sendChannel.Reader.ReadAllAsync(token))
                await Transport.WritePacketAsync(packet, token);
        }
        catch (ChannelClosedException)
        {
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Session-requested shutdown, not a send failure.
        }
    }

    public bool TryQueuePacket(IContextualPacket packet)
        => TryQueuePacket(default, packet);

    /// <summary>
    /// Returns false once the session no longer accepts sends, without throwing.
    /// </summary>
    public bool TryQueuePacket(PacketEnvelope envelope, IContextualPacket packet)
        => sendChannel.Writer.TryWrite(new(envelope, packet));

    /// <summary>Replies to a request envelope; returns false once sends are closed.</summary>
    public bool TryRespond<TResponse>(PacketEnvelope requestEnvelope, TResponse response)
        where TResponse : IPacketResponse
        => TryQueuePacket(PacketEnvelope.ReplyTo(requestEnvelope.RequestID), response);

    public async IAsyncEnumerable<EnvelopedPacket> ReadPacketsAsync(
        [EnumeratorCancellation] CancellationToken token = default
    )
    {
        await foreach (EnvelopedPacket packet in receiveChannel.Reader.ReadAllAsync(token))
            yield return packet;
    }

    /// <summary>Non-blocking read for game frames. Must not be combined with another reader.</summary>
    public bool TryReadPacket(out EnvelopedPacket packet)
    {
        return receiveChannel.Reader.TryRead(out packet);
    }

    /// <summary>
    /// Sends a request and resolves it once: an answer, a timeout, cancellation, or the end of
    /// the session. Response packets are consumed here and never reach <see cref="TryReadPacket"/>.
    /// </summary>
    public Task<RequestResult<TResponse>> RequestAsync<TResponse>(
        IPacketRequest<TResponse> packet,
        TimeSpan timeout,
        CancellationToken cancellationToken = default
    ) where TResponse : IPacketResponse
    {
        return pendingRequests.RequestAsync(
            packet,
            timeout,
            cancellationToken,
            id => TryQueuePacket(PacketEnvelope.FromRequest(id), packet)
        );
    }

    internal async Task<ConnectionEndInfo> ServeAsync(TimeSpan idleTimeout, Task requestedClose)
    {
        using CancellationTokenSource cts = new();
        Task<ConnectionEndInfo> reading = ReadLoopAsync(idleTimeout, cts.Token);
        Task sending = SendPacketsLoopAsync(cts.Token);
        Task winner = await Task.WhenAny(reading, sending, requestedClose);
        StopAcceptingWork();

        ConnectionEndInfo end;
        try
        {
            await winner;
            end = winner == reading ? reading.Result : new(ConnectionEndKind.Closed, null, null);
        }
        catch (Exception e)
        {
            end = new(ConnectionEndKind.Error, null, e);
        }

        Transport.Abort();
        try
        {
            cts.Cancel();
        }
        catch (AggregateException e)
        {
            if (winner != requestedClose && end.Kind == ConnectionEndKind.Closed)
                end = new(ConnectionEndKind.Error, null, e);
        }

        // A protocol termination already read from the wire takes precedence over shutdown-induced errors.
        await Task.WhenAll(reading, sending).ConfigureAwait(
            ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (reading.IsCompletedSuccessfully && reading.Result.Kind is ConnectionEndKind.RemoteDisconnect or ConnectionEndKind.Error)
            return reading.Result;
        return end;
    }

    private async Task<ConnectionEndInfo> ReadLoopAsync(TimeSpan idleTimeout, CancellationToken token)
    {
        byte[] headerBuffer = new byte[Connection.PacketHeaderSize];
#if PACKET_TRACING
        System.Text.Json.JsonSerializerOptions jsonOptions = new()
        {
            IncludeFields = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        };
#endif
        while (true)
        {
            using CancellationTokenSource idleCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            idleCts.CancelAfter(idleTimeout);

            EnvelopedPacket? packet;
            try
            {
                // The idle deadline is passed into the read itself, so awaiting this loop
                // guarantees no framed read is still in flight afterwards.
                packet = await Transport.ReadAsync(headerBuffer, idleCts.Token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                return new(ConnectionEndKind.IdleTimeout, null, null);
            }

            if (packet is null)
                return new(ConnectionEndKind.Closed, null, null);

            EnvelopedPacket frame = packet.Value;
#if PACKET_TRACING
            TracePacket(frame, jsonOptions);
#endif
            if (frame.Envelope.IsResponse)
            {
                ResponseMatch match = pendingRequests.TakeResponse(
                    frame.Envelope.RequestID,
                    frame.Packet,
                    out string? protocolError
                );
                switch (match)
                {
                case ResponseMatch.Matched:
                    continue;
                case ResponseMatch.WrongType:
                    // A valid packet paired with the wrong request is a protocol violation
                    // we cannot recover from.
                    return new(ConnectionEndKind.Error, null, new InvalidDataException(protocolError));
                default:
                    continue;
                }
            }

            if (frame.Packet is PacketPing)
            {
                TryRespond(frame.Envelope, new PacketPong());
                continue;
            }

            if (frame.Packet is PacketDisconnected disconnected)
            {
                return new(ConnectionEndKind.RemoteDisconnect, disconnected.Message, null)
                {
                    RemoteReason = disconnected.Reason,
                };
            }

            receiveChannel.Writer.TryWrite(frame);
        }
    }

#if PACKET_TRACING
    private static void TracePacket(EnvelopedPacket frame, System.Text.Json.JsonSerializerOptions jsonOptions)
    {
        IContextualPacket packet = frame.Packet;
        string typeName = packet.GetType().ToString();
        if (typeName.Contains("Frame", StringComparison.Ordinal)
            || typeName.Contains("PingData", StringComparison.Ordinal)
            || typeName.Contains("UpdateOnlineStatus", StringComparison.Ordinal)
            || typeName.Contains("PlayedAudio", StringComparison.Ordinal)
            || typeName.Contains("PacketPing", StringComparison.Ordinal))
            return;

        ConsoleColor foreground = Console.ForegroundColor;
        try
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine($"== Type: {packet.GetType()} ==");
            IFormatProvider culture = System.Globalization.CultureInfo.InvariantCulture;
            if (frame.Envelope.Flags != PacketEnvelopeFlags.None)
            {
                string sender = frame.Envelope.HasSender ? frame.Envelope.SenderPlayerID.ToString(culture) : "-";
                string request = frame.Envelope.HasRequestID ? frame.Envelope.RequestID.ToString(culture) : "-";
                Console.WriteLine($"envelope: sender={sender}, request={request}");
            }
            Console.ForegroundColor = ConsoleColor.DarkGreen;
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize((object)packet, jsonOptions));
        }
        finally
        {
            Console.ForegroundColor = foreground;
        }
    }
#endif
}
