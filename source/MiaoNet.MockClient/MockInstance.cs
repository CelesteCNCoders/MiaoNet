using MiaoNet.ClientShared;
using MiaoNet.Shared;

namespace MiaoNet.MockClient;

public sealed class MockInstance : IAsyncDisposable
{
    private const string HostName = "127.0.0.1";
    private const int Port = 21473;

    private Vector2 position;

    public readonly string Name;

    private readonly PlayerLocation location;

    private readonly CancellationTokenSource instanceCts = new();
    private readonly Task processTask;
    private int closeRequested;

    public MockInstance(string name, PlayerLocation location)
    {
        this.location = location;
        Name = name;
        processTask = ProcessAsync(instanceCts.Token);
        _ = processTask.ContinueWith(t =>
        {
            if (t.IsFaulted)
                Log($"{t.Exception}");
        }, TaskScheduler.Default);
    }

    private async Task FrameLoop(MiaoNetSession connection, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            position = new(position.X + Random.Shared.Next(0, 30) / 60f, position.Y);
            PlayerStateDelta d = new(position, "idle", 0, Vector2.One, PlayerStateDelta.FrameFlags.None, PlayerStateFlags.FacingLeft);
            connection.TryQueuePacket(new PacketPlayerFrame(d));

            await Task.Delay((int)(1f / 60f * 1000f), token);
        }
    }

    private async Task ProcessAsync(CancellationToken token)
    {
        PlayerInfo playerInfo = new(-1, Name, string.Empty, string.Empty, Color.White);
        byte[] authData = RefBinarySerialization.Serialize(playerInfo);
        HandshakeData handshakeData = new(0, false, authData, []);

        ClientConnectionOptions options = new(
            HostName,
            Port,
            handshakeData,
            CheckRevocation: true,
            ClientConnectionOptions.DefaultConnectTimeout,
            ClientConnectionOptions.DefaultIdleTimeout
        );

        await using var lifetime = MiaoNetSessionLifetime.Start(options);
        using var registration = token.Register(lifetime.RequestClose);
        MiaoNetSession connection = await lifetime.Established;
        Log("Connected.");

        connection.TryQueuePacket(
            new PacketPlayerLocationChanged(
                location,
                new PlayerState()
                {
                    Position = position,
                    Animation = "idle",
                    AnimationFrame = 0,
                    Scale = Vector2.One,
                    StateFlags = PlayerStateFlags.FacingLeft,
                    Dashes = 1,
                    DeltaTime = 0f,
                    PlayerSpriteMode = PlayerSpriteMode.Madeline,
                    HoldableInfo = new HoldableInfo(),
                    FollowerInfos = Array.Empty<FollowerInfo>(),
                    WindDirection = Vector2.Zero
                }
            )
        );

        Task frameTask = FrameLoop(connection, token);
        Task receivingTask = HandlePacketsAsync(connection, token);

        Task firstCompleted = await Task.WhenAny(lifetime.Completion, frameTask, receivingTask);
        if (firstCompleted != lifetime.Completion)
        {
            instanceCts.Cancel();
            lifetime.RequestClose();
        }

        ConnectionEndInfo end = await lifetime.Completion;
        Log($"Session ended: {end}.");
        Exception? error = end.Error;
        if (error is not null)
            Log(error.ToString());

        instanceCts.Cancel();
        try
        {
            await Task.WhenAll(frameTask, receivingTask);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        { }
        catch (Exception e)
        {
            Log($"Background task failed: {e}");
        }
    }

    private async Task HandlePacketsAsync(MiaoNetSession connection, CancellationToken token)
    {
        await foreach (EnvelopedPacket frame in connection.ReadPacketsAsync(token))
        {
            if (frame.Packet is not PacketBeTeleportedRequest teleportRequest)
                continue;

            Log($"Received teleport request from player {teleportRequest.SourcePlayerID}");
            var locationData = new PlayerSessionData(
                position: position,
                respawnPoint: position,
                inventory: new PlayerSessionData.PlayerInventory(1, false, true, false),
                stringFlags: Array.Empty<string>(),
                levelStringFlags: Array.Empty<string>(),
                strawberries: Array.Empty<PlayerSessionData.StringIntPair>(),
                doNotLoad: Array.Empty<PlayerSessionData.StringIntPair>(),
                keys: Array.Empty<PlayerSessionData.StringIntPair>(),
                counters: Array.Empty<PlayerSessionData.StringIntPair>(),
                startCheckpoint: null,
                colorGrade: null,
                summitGems: 0,
                flags: PlayerSessionData.SessionFlags.FirstLevel,
                lightingAlphaAdd: 0f,
                bloomBaseAdd: 0f,
                darkRoomAlpha: 0f,
                time: 0,
                coreMode: CoreModes.None
            );
            connection.TryRespond(frame.Envelope, new PacketBeTeleportedResponse(locationData));
        }
    }

    private void Log(string msg)
    {
        Console.WriteLine($"[{DateTime.Now:t}] [{Name}] {msg}");
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closeRequested, 1) != 0)
            return;

        instanceCts.Cancel();
        await processTask.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        instanceCts.Dispose();
    }
}