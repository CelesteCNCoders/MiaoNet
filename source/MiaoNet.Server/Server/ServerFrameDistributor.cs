using MiaoNet.Shared;

namespace MiaoNet.Server;

internal sealed class ServerFrameDistributor
{
    private readonly ServerState state;

    public ServerFrameDistributor(ServerState state)
    {
        this.state = state;
    }

    public void QueueFrame(ServerPlayer source, ServerMap map, PacketPlayerFrame packet)
    {
        using var mapLock = map.StateLock.AcquireReadLock();
        lock (source.Frames.Sync)
        {
            bool sample = state.TickRate > state.CrossRoomTickRate;
            if (!sample && source.Frames.Pending)
                Flush(source, map, 0);

            source.State!.ApplyDelta(packet.StateDelta);
            var envelope = PacketEnvelope.FromSender(source.ID);
            bool hasDistantViewer = false;
            foreach (var target in map.Players)
            {
                if (target == source)
                    continue;
                if (!sample || IsFullRate(source, target))
                    target.Endpoint.TryQueuePacket(envelope, packet);
                else
                    hasDistantViewer = true;
            }
            if (hasDistantViewer)
                source.Frames.Add(packet.StateDelta);
        }
    }

    // Only sample a pair that shared the entire window, so a snapshot or room
    // change never replays the prefix of a partially received sample.
    private static bool IsFullRate(ServerPlayer source, ServerPlayer target)
        => source.Location.Room == target.Location.Room
            || source.ViewRevision > source.Frames.WindowRevision
            || target.ViewRevision > source.Frames.WindowRevision;

    public static void ChangeRoom(ServerPlayer player, ServerMap map, PlayerLocation location)
    {
        using var mapLock = map.StateLock.AcquireWriteLock();
        Flush(player, map, 0);
        foreach (var source in map.Players)
        {
            if (!source.Frames.Pending || IsFullRate(source, player))
                continue;
            var sample = new PacketSampledPlayerFrame(0, source.Frames.Sample(source.State!));
            player.Endpoint.TryQueuePacket(PacketEnvelope.FromSender(source.ID), sample);
        }
        map.BeginView(player);
        player.Location = location;
    }

    public void FlushPending()
    {
        ushort milliseconds = state.SampleMilliseconds;
        foreach (var channel in state.Channels.Values)
        {
            foreach (var map in channel.Maps.Values)
            {
                using var mapLock = map.StateLock.AcquireReadLock();
                foreach (var source in map.Players)
                {
                    lock (source.Frames.Sync)
                        Flush(source, map, milliseconds);
                }
            }
        }
    }

    private static void Flush(ServerPlayer source, ServerMap map, ushort milliseconds)
    {
        if (source.Frames.Pending)
        {
            var envelope = PacketEnvelope.FromSender(source.ID);
            PacketSampledPlayerFrame? sample = null;
            foreach (var target in map.Players)
            {
                if (IsFullRate(source, target))
                    continue;
                sample ??= new(milliseconds, source.Frames.Sample(source.State!));
                target.Endpoint.TryQueuePacket(envelope, sample);
            }
        }
        source.Frames.EndWindow(map.ViewRevision);
    }
}
