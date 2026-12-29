// 将游戏缓存目录和日志接入可独立测试的头像缓存。
namespace Celeste.Mod.MiaoNet;

public static class AvatarManager
{
    private static readonly AvatarCache Cache = CreateCache();

    private static AvatarCache CreateCache()
    {
        HttpClient client = new();
        client.DefaultRequestHeaders.Add("User-Agent", "MiaoNet Client Avatar Http Client");
        return new AvatarCache(Path.Combine(Everest.Loader.PathCache, "MiaoNet", "AvatarCache"), client,
            error => Logger.Warn(LT.MiaoNetAvatar, $"头像缓存读取或更新失败 ({error.GetType().Name})。"));
    }

    public static void PersistStateToDisk() => Cache.PersistStateToDisk();

    public static ValueTask<string> GetAsync(Uri uri) => new(Cache.GetAsync(uri));
}
