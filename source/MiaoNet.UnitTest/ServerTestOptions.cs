using MiaoNet.Server;
using Microsoft.Extensions.Options;

namespace MiaoNet.UnitTest;

internal static class ServerTestOptions
{
    public static IOptionsMonitor<KickReasonOptions> KickReasons { get; } = new TestOptionsMonitor<KickReasonOptions>(
        new KickReasonOptions
    {
            English = new KickReasonStrings
            {
                TooManyFollowers = "Too many followers.",
                TooManyFireworks = "Too many fireworks.",
                ChatTooLong = "Chat too long."
            },
            SChinese = new KickReasonStrings
            {
                TooManyFollowers = "跟随物数量过多。",
                TooManyFireworks = "烟花数量过多。",
                ChatTooLong = "聊天消息过长。"
            }
        }
    );

    private sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
