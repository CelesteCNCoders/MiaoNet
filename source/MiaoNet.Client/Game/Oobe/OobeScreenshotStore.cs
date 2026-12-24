namespace Celeste.Mod.MiaoNet;

internal sealed class OobeScreenshotStore : IDisposable
{
    private readonly Dictionary<string, MTexture> images = [];
    private readonly List<VirtualTexture> loadedImages = [];

    internal IReadOnlyDictionary<string, MTexture> Images => images;

    internal void Load()
    {
        foreach (string path in OobeScreenshots.All)
        {
            if (images.ContainsKey(path))
                continue;

            var asset = Everest.Content.Get(path);
            if (asset is null)
            {
                Logger.Warn(LT.MiaoNetOobe, $"Missing screenshot asset \"{path}\".");
                continue;
            }

            var texture = VirtualContent.CreateTexture(asset);
            if (texture.Width <= 0 || texture.Height <= 0)
            {
                Logger.Warn(LT.MiaoNetOobe, $"Screenshot asset \"{path}\" has an invalid size.");
                texture.Dispose();
                continue;
            }

            loadedImages.Add(texture);
            images[path] = new MTexture(texture);
        }
    }

    public void Dispose()
    {
        foreach (var texture in loadedImages)
            texture.Dispose();
        loadedImages.Clear();
        images.Clear();
    }
}
