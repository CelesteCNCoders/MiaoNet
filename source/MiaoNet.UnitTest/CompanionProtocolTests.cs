using Celeste.Mod.MiaoNet;
using MiaoNet.Shared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class CompanionProtocolTests
{
    [TestMethod]
    public void ChatTargetsUseTheCurrentSessionsChannelAndPlayerIds()
    {
        var state = CreateState();
        var request = CompanionProtocol.Parse("""{"type":"send","session":"game","id":1,"channelId":5,"text":" hello "}""")!;
        var chat = (PacketSendChatMessage)request.CreatePacket(state, "game")!;
        Assert.AreEqual(5, chat.ChatChannelID);
        Assert.AreEqual("hello", chat.Content);
        Assert.IsNull(request.CreatePacket(state, "other"));

        var whisper = CompanionProtocol.Parse("""{"type":"send","session":"game","id":2,"playerId":2,"text":"hi"}""")!;
        var packet = (PacketSendPrivateChatMessage)whisper.CreatePacket(state, "game")!;
        Assert.AreEqual(2, packet.TargetPlayerID);
        Assert.AreEqual("hi", packet.Content);
        state.OnPlayerLeft(2);
        Assert.IsNull(whisper.CreatePacket(state, "game"));
    }

    [TestMethod]
    [DataRow("{not JSON")]
    [DataRow("{\"type\":\"send\",\"session\":\"game\",\"id\":1,\"channelId\":6,\"text\":\"read only\"}")]
    [DataRow("{\"type\":\"send\",\"session\":\"game\",\"id\":1,\"playerId\":2,\"channelId\":5,\"text\":\"both\"}")]
    [DataRow("{\"type\":\"send\",\"session\":\"game\",\"id\":1,\"channelId\":5,\"text\":\"  \"}")]
    [DataRow("{\"type\":\"emote\",\"session\":\"game\",\"id\":1,\"channelId\":5,\"text\":\"wave\"}")]
    public void RejectsInvalidRequests(string json)
        => Assert.IsNull(CompanionProtocol.Parse(json)?.CreatePacket(CreateState(), "game"));

    [TestMethod]
    public void ChatEnforcesServerLengthInUtf16Units()
    {
        var state = CreateState();
        string text = new string('a', 62) + "🐈";
        var accepted = CompanionProtocol.Parse($$"""{"type":"send","session":"game","id":1,"channelId":5,"text":"{{text}}"}""");
        var rejected = CompanionProtocol.Parse($$"""{"type":"send","session":"game","id":1,"channelId":5,"text":"{{text}}!"}""");
        Assert.IsNotNull(accepted?.CreatePacket(state, "game"));
        Assert.IsNull(rejected?.CreatePacket(state, "game"));
    }

    [TestMethod]
    [DataRow("p12:wave/ 3 2 1 !")]
    [DataRow("i:heart")]
    [DataRow("g:crystal 0 1 2")]
    public void ImageEmotesAreDisplayedAsSingleLineExpressions(string expression)
    {
        Assert.IsTrue(EmoteData.TryParse(expression, out var emote));
        Assert.AreEqual(expression, CompanionProtocol.FormatEmote(emote));
    }

    private static ClientState CreateState()
    {
        ClientState state = new(new PacketClientInitial(
            0, 1, new(1, "self", "", "", Color.White), [new(0, new ChannelInfo("main"))],
            [new(5, "public", "Public", "", Color.White, ChatChannelFlags.CanSend),
             new(6, "news", "News", "", Color.White, ChatChannelFlags.None)], [], new("", ""), ""
        ), showAvatar: false);
        state.OnNewPlayerJoined(0, 2, new(2, "peer", "", "", Color.White), PlayerGlobalFlags.None);
        return state;
    }
}
