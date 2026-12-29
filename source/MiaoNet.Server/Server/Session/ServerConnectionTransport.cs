using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipelines;
using System.Threading.Channels;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;

namespace MiaoNet.Server;

internal sealed class ServerConnectionTransport : IPacketSerializationContext
{
    private readonly INetworkConnection networkConnection;
    private readonly string player;
    private readonly ILogger<ServerConnectionTransport> logger;
    private readonly ServerConnectionOptions options;
    private readonly MiaoMetricsService metricsService;
    private readonly ChannelReader<EnvelopedPacket> channelReader;
    private const int TcpBufferSize = 2048;
    private readonly Pipe pipe = new();
    public PooledStringManager PooledStringManager { get; } = new(KnownPooledStrings.All);

    internal ServerConnectionTransport(
        INetworkConnection networkConnection,
        string player,
        ILogger<ServerConnectionTransport> logger,
        ServerConnectionOptions options,
        MiaoMetricsService metricsService,
        ChannelReader<EnvelopedPacket> channelReader
    )
    {
        this.networkConnection = networkConnection;
        this.player = player;
        this.logger = logger;
        this.options = options;
        this.metricsService = metricsService;
        this.channelReader = channelReader;
    }

    internal async Task ReceiveAsync(CancellationToken token)
    {
        var pipeWriter = pipe.Writer;
        try
        {
            while (true)
            {
                var mem = pipeWriter.GetMemory(TcpBufferSize);
                int received = await networkConnection.Stream.ReadAsync(mem, token);
                if (received is 0 || token.IsCancellationRequested)
                    break;

                pipeWriter.Advance(received);

                FlushResult flushResult = await pipeWriter.FlushAsync(token);
                if (flushResult.IsCompleted)
                    break;
            }
        }
        finally
        {
            await pipeWriter.CompleteAsync();
        }
        logger.LogDebug("Receiving task finished for {player}.", player);
    }

    internal async Task ProcessAsync(Func<PacketEnvelope, IContextualPacket, ValueTask> packetHandler, CancellationToken token)
    {
        try
        {
            long leftoverBytes = await ProcessPacketsAsync(
                pipe.Reader,
                this,
                (frame, bytesConsumed) =>
                {
                    metricsService.RecordPacketTcpDownload(1, bytesConsumed);
                    return packetHandler(frame.Envelope, frame.Packet);
                },
                token
            );
            if (leftoverBytes > 0)
            {
                logger.LogWarning(
                    AppEvents.Connection,
                    "Connection closed for {player} with {leftover} bytes that do not form a complete packet frame.",
                    player,
                    leftoverBytes
                );
            }
            logger.LogDebug("Processing task finished for {player}.", player);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            logger.LogDebug("Processing task stopped for {player}.", player);
        }
    }

    internal static async Task<long> ProcessPacketsAsync(
        PipeReader pipeReader,
        IPacketSerializationContext context,
        Func<EnvelopedPacket, int, ValueTask> packetHandler,
        CancellationToken token
    )
    {
        try
        {
            long leftoverBytes = 0;
            while (true)
            {
                ReadResult result = await pipeReader.ReadAsync(token);
                ReadOnlySequence<byte> buffer = result.Buffer;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    long lengthBeforePacket = buffer.Length;
                    if (!TryParsePacket(ref buffer, out EnvelopedPacket frame, context))
                        break;
                    int bytesConsumed = checked((int)(lengthBeforePacket - buffer.Length));
                    await packetHandler(frame, bytesConsumed);
                }

                long leftover = buffer.Length;
                pipeReader.AdvanceTo(buffer.Start, buffer.End);
                if (result.IsCompleted)
                {
                    leftoverBytes = leftover;
                    break;
                }
            }
            return leftoverBytes;
        }
        finally
        {
            await pipeReader.CompleteAsync();
        }
    }

    internal async Task SendAsync(CancellationToken token)
    {
        ByteArrayBufferWriter batch = new(512);
        TimeSpan batchInterval = options.SendBatchInterval;
        int batchSize = options.SendBatchSize;
        TimeProvider timeProvider = TimeProvider.System;

        // wait for data
        while (await channelReader.WaitToReadAsync(token))
        {
            int packetsCount = 0;
            Task? window = null;
            while (true)
            {
                // then read them
                bool flush = false;
                while (channelReader.TryRead(out var packet))
                {
                    PacketFraming.WritePacket(batch, packet.Envelope, packet.Packet, this);
                    packetsCount++;
                    if (packet.Packet is PacketDisconnected || !packet.Packet.CanBatch || batch.WrittenCount >= batchSize)
                    {
                        flush = true;
                        break;
                    }
                }

                if (flush) break;

                // not full, wait for more data
                // and also start a timer, we'll flush when the timer elapses or the batch size is reached
                window ??= Task.Delay(batchInterval, timeProvider, token);
                Task<bool> waitTask = channelReader.WaitToReadAsync(token).AsTask();
                if (await Task.WhenAny(waitTask, window) == window)
                {
                    // timer elapsed or cancelled, flush it
                    await window;
                    break;
                }
                else
                {
                    // if channel completed, flush the remaining data and exit
                    // else, continue the loop to read more data
                    bool channelCompleted = !await waitTask;
                    if (channelCompleted)
                        break;
                    else
                        continue;
                }
            }

            int size = batch.WrittenCount;
            Debug.Assert(size > 0);

            await networkConnection.Stream.WriteAsync(batch.WrittenMemory, token);
            metricsService.RecordPacketTcpUpload(packetsCount, size);

            batch.Clear();
        }
        logger.LogDebug("Sending task finished for {player}.", player);
    }

    internal static bool TryParsePacket(
        ref ReadOnlySequence<byte> sequence,
        out EnvelopedPacket frame,
        IPacketSerializationContext context
    )
    {
        const int HeadSize = Connection.PacketHeaderSize;
        if (sequence.Length < HeadSize)
        {
            frame = default;
            return false;
        }
        Span<byte> headSpan = stackalloc byte[HeadSize];
        sequence.Slice(0, HeadSize).CopyTo(headSpan);
        ushort size = BinaryPrimitives.ReadUInt16LittleEndian(headSpan);
        byte id = headSpan[sizeof(ushort)];
        byte flags = headSpan[sizeof(ushort) + sizeof(byte)];

        ReadOnlySequence<byte> payloadSequence = sequence.Slice(HeadSize);
        if (payloadSequence.Length < size)
        {
            frame = default;
            return false;
        }

        byte[]? rented = null;
        Span<byte> payloadSpan = size <= 1024
            ? stackalloc byte[size]
            : (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
        try
        {
            payloadSequence.Slice(0, size).CopyTo(payloadSpan);
            sequence = payloadSequence.Slice(size);

            RefBinaryReader reader = new(payloadSpan);
            PacketEnvelope envelope = PacketEnvelope.ReadOptional(ref reader, (PacketEnvelopeFlags)flags);
            var readHandler = PacketRegistry.GetPacketReader(id);
            frame = new(envelope, readHandler(ref reader, context));
            return true;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
