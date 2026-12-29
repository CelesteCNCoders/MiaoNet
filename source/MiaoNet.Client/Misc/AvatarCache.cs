// 缓存解码后的头像，兼容旧版直接保存 HTTP 响应的数字文件名和索引。
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Celeste.Mod.MiaoNet;

internal sealed class AvatarCache
{
    private sealed record CacheInfo
    {
        public required string FileName { get; init; }
        public DateTime FetchTime { get; init; }
        public TimeSpan? CacheControlMaxAge { get; init; }
        public DateTimeOffset? LastModified { get; init; }
        public string? ETag { get; init; }
        public long PngLength { get; init; }
        public DateTime PngWriteTime { get; init; }
    }

    private sealed record Index(int id, Dictionary<Uri, CacheInfo> clone);

    private readonly string directory;
    private readonly HttpClient http;
    private readonly Action<Exception> warn;
    private readonly ConcurrentDictionary<Uri, CacheInfo> entries = new();
    private readonly ConcurrentDictionary<Uri, Lazy<Task<string>>> pending = new();
    private readonly SemaphoreSlim slots = new(4);
    private int nextID;

    public AvatarCache(string directory, HttpClient http, Action<Exception> warn)
    {
        this.directory = directory;
        this.http = http;
        this.warn = warn;

        try
        {
            string path = Path.Combine(directory, ".json");
            if (!File.Exists(path))
                return;

            Index? index = JsonSerializer.Deserialize<Index>(File.ReadAllText(path));
            if (index?.clone is null)
                return;

            nextID = Math.Max(0, index.id);
            foreach (var (uri, entry) in index.clone)
            {
                if (entry?.FileName is not string name ||
                    !int.TryParse(Path.GetFileNameWithoutExtension(name), out int id) ||
                    id < 1 || name != $"{id}.png")
                    continue;

                entries[uri] = entry;
                nextID = Math.Max(nextID, id);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or FormatException)
        {
            warn(e);
        }
    }

    public void PersistStateToDisk()
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, ".json");
        var snapshot = entries.ToDictionary();
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(new Index(nextID, snapshot)));
        File.Move(path + ".tmp", path, true);
    }

    public Task<string> GetAsync(Uri uri)
    {
        if (!uri.IsAbsoluteUri || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException("无效的头像地址。", nameof(uri));

        return pending.GetOrAdd(uri, key => new Lazy<Task<string>>(() => LoadAsync(key))).Value;
    }

    private async Task<string> LoadAsync(Uri uri)
    {
        await slots.WaitAsync().ConfigureAwait(false);
        try
        {
            entries.TryGetValue(uri, out CacheInfo? entry);
            string path = Path.Combine(directory, entry?.FileName ?? $"{Interlocked.Increment(ref nextID)}.png");
            if (entry is not null)
            {
                entry = await ValidateAsync(path, entry).ConfigureAwait(false);
                if (entry is not null)
                {
                    entries[uri] = entry;
                    if (entry.CacheControlMaxAge is TimeSpan age && DateTime.UtcNow - entry.FetchTime < age)
                        return path;
                }
                else
                {
                    entries.TryRemove(uri, out _);
                }
            }

            try
            {
                entries[uri] = await FetchAsync(uri, path, entry).ConfigureAwait(false);
            }
            catch (Exception e) when (entry is not null && File.Exists(path) &&
                e is HttpRequestException or OperationCanceledException or InvalidDataException or IOException)
            {
                // 更新失败时继续显示上次已确认可解码的头像。
                warn(e);
            }
            return path;
        }
        finally
        {
            slots.Release();
            pending.TryRemove(uri, out _);
        }
    }

    private async Task<CacheInfo?> ValidateAsync(string path, CacheInfo entry)
    {
        FileInfo file = new(path);
        if (!file.Exists || file.Length is 0 or > AvatarImage.MaxBytes)
            return null;
        if (file.Length == entry.PngLength && file.LastWriteTimeUtc == entry.PngWriteTime)
            return entry;

        try
        {
            // 旧缓存可能是伪装成 PNG 的 WebP。转换后仍可复用原始 HTTP 校验器。
            byte[] bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            return await SavePngAsync(path, bytes, entry).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            warn(e);
            return null;
        }
    }

    private async Task<CacheInfo> FetchAsync(Uri uri, string path, CacheInfo? entry)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(20));
        using HttpRequestMessage request = new(HttpMethod.Get, uri);
        if (entry is not null)
        {
            if (EntityTagHeaderValue.TryParse(entry.ETag, out var tag))
                request.Headers.IfNoneMatch.Add(tag);
            request.Headers.IfModifiedSince = entry.LastModified;
        }

        using HttpResponseMessage response = await http.SendAsync(request,
            HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        var maxAge = response.Headers.CacheControl?.MaxAge;
        var lastModified = response.Content.Headers.LastModified;
        string? eTag = response.Headers.ETag?.ToString();

        if (response.StatusCode == HttpStatusCode.NotModified && entry is not null)
        {
            var valid = await ValidateAsync(path, entry).ConfigureAwait(false);
            if (valid is null)
                return await FetchAsync(uri, path, null).ConfigureAwait(false);

            return valid with
            {
                FetchTime = DateTime.UtcNow,
                CacheControlMaxAge = maxAge ?? entry.CacheControlMaxAge,
                LastModified = lastModified ?? entry.LastModified,
                ETag = eTag ?? entry.ETag
            };
        }

        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > AvatarImage.MaxBytes)
            throw new InvalidDataException("头像文件超过大小限制。");

        await using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[32768];
        int count;
        while ((count = await body.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + count > AvatarImage.MaxBytes)
                throw new InvalidDataException("头像文件超过大小限制。");
            buffer.Write(chunk, 0, count);
        }

        return await SavePngAsync(path, buffer.GetBuffer().AsMemory(0, (int)buffer.Length), new CacheInfo
        {
            FileName = Path.GetFileName(path),
            FetchTime = DateTime.UtcNow,
            CacheControlMaxAge = maxAge,
            LastModified = lastModified,
            ETag = eTag
        }).ConfigureAwait(false);
    }

    private static async Task<CacheInfo> SavePngAsync(string path, ReadOnlyMemory<byte> bytes, CacheInfo entry)
    {
        byte[] png = await Task.Run(() => AvatarImage.ToPng(bytes)).ConfigureAwait(false);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string tmp = path + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, png).ConfigureAwait(false);
            File.Move(tmp, path, true);
        }
        finally
        {
            File.Delete(tmp);
        }
        return entry with { PngLength = png.Length, PngWriteTime = File.GetLastWriteTimeUtc(path) };
    }
}
