using System.Text.Json;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class ServerStatusSnapshotTests
{
    [TestMethod]
    public void ConfiguredFrameRatesInitializeServerState()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddOptions();
        services.Configure<MiaoServerOptions>(options =>
        {
            options.TickRate = 5;
            options.CrossRoomTickRate = 15;
        });
        services.AddSingleton<NetworkListenerFactory>(_ => _ => new UnusedListener());
        services.AddSingleton<IMiaoAuthenticator>(new TestAuthenticator());
        services.AddMiaoServer();
        using var provider = services.BuildServiceProvider();

        var administration = provider.GetRequiredService<IServerAdministration>();
        var initial = administration.GetStatusSnapshot();
        Assert.AreEqual(5, initial.TickRate);
        Assert.AreEqual(15, initial.CrossRoomTickRate);
        Assert.IsTrue(administration.TrySetCrossRoomTickRate(1));
        Assert.IsFalse(administration.TrySetCrossRoomTickRate(0));
        Assert.IsFalse(administration.TrySetCrossRoomTickRate(61));
        var current = administration.GetStatusSnapshot();
        Assert.AreEqual(1, current.CrossRoomTickRate);
        Assert.AreEqual(5, current.TickRate);
        Assert.AreEqual(15, initial.CrossRoomTickRate);
    }

    [TestMethod]
    public void StatusJsonKeepsCapturedMembershipAndLocationAfterPlayersMove()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<NetworkListenerFactory>(_ => _ => new UnusedListener());
        services.AddSingleton<IMiaoAuthenticator>(new TestAuthenticator());
        services.AddMiaoServer();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        _ = provider.GetRequiredService<IHostedService>();
        var service = provider.GetRequiredService<IServerAdministration>();
        ServerState state = provider.GetRequiredService<ServerState>();
        ServerChannel main = state.Channels[ChannelInfo.MainChannelID];
        ServerChannel hidden = state.CreateNewChannel(new ChannelInfo("!hidden"));
        state.AddChannel(hidden);
        PlayerLocation oldLocation = new("map", AreaMode.Normal, "old-room");
        ServerPlayer player = ServerTestSession.Create(main, state.AllocatePlayerID(), new PlayerInfo(1, "player", "", "", Color.White), out _).Player;
        player.Location = oldLocation;
        state.AddPlayer(player);
        state.PlayerChannelMove(player, main, hidden);

        ServerStatusSnapshot captured = service.GetStatusSnapshot();
        state.PlayerChannelMove(player, hidden, main);
        player.Location = new("map", AreaMode.Normal, "new-room");
        state.RemovePlayer(player);

        using JsonDocument document = JsonDocument.Parse(JsonSerializer.Serialize(captured));
        JsonElement status = document.RootElement;
        Assert.AreEqual(1, status.GetProperty("PlayersCount").GetInt32());
        JsonElement.ArrayEnumerator channels = status.GetProperty("Channels").EnumerateArray();
        Assert.AreEqual(2, channels.Count());
        JsonElement mainJson = channels.Single(channel => channel.GetProperty("ID").GetInt32() == main.ID);
        Assert.AreEqual(0, mainJson.GetProperty("Players").GetArrayLength());
        JsonElement privateJson = channels.Single(channel => channel.GetProperty("ID").GetInt32() == hidden.ID);
        Assert.AreEqual("!hidden", privateJson.GetProperty("Name").GetString());
        Assert.IsTrue(privateJson.GetProperty("IsPrivate").GetBoolean());
        JsonElement playerJson = privateJson.GetProperty("Players").EnumerateArray().Single();
        Assert.AreEqual(player.ID, playerJson.GetProperty("ID").GetInt32());
        Assert.AreEqual("player", playerJson.GetProperty("Name").GetString());
        Assert.AreEqual(oldLocation.ToString(), playerJson.GetProperty("Location").GetString());
    }

    private sealed class UnusedListener : INetworkListener
    {
        public void Listen() => throw new NotSupportedException();
        public Task<IPendingNetworkConnection> AcceptAsync(CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
