using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiaoNet.ClientShared;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class AvatarCacheManagerTests
{
    private readonly string cacheDirectory = Path.Combine(Path.GetTempPath(), "MiaoNetTests", Guid.NewGuid().ToString("N"));

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(cacheDirectory))
            Directory.Delete(cacheDirectory, true);
    }

    [TestMethod]
    public async Task FreshCache_AvoidsAdditionalHttpRequests()
    {
        int requests = 0;
        List<AvatarCacheManagerEventKind> events = [];
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([1, 2, 3])
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }));
        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/avatar");

        string firstPath = await manager.GetAsync(uri);
        string secondPath = await manager.GetAsync(uri);

        Assert.AreEqual(firstPath, secondPath);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(firstPath));
        Assert.AreEqual(1, requests);
        CollectionAssert.AreEqual(
            new[] { AvatarCacheManagerEventKind.RequestStarted, AvatarCacheManagerEventKind.CacheHit },
            events
        );
    }

    [TestMethod]
    public async Task ExpiredCache_RevalidatesAndKeepsImageWhenNotModified()
    {
        int requests = 0;
        bool conditionalHeaderSent = false;
        List<AvatarCacheManagerEventKind> events = [];
        using HttpClient client = new(new DelegateHandler(request =>
        {
            requests++;
            if (requests == 1)
            {
                HttpResponseMessage response = new(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent([4, 5, 6])
                };
                response.Headers.CacheControl = new() { MaxAge = TimeSpan.Zero };
                response.Headers.ETag = new EntityTagHeaderValue("\"avatar-v1\"");
                return response;
            }

            conditionalHeaderSent = request.Headers.IfNoneMatch.Any(tag => tag.Tag == "\"avatar-v1\"");
            HttpResponseMessage notModified = new(HttpStatusCode.NotModified);
            notModified.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return notModified;
        }));
        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/avatar");

        string imagePath = await manager.GetAsync(uri);
        string returnedPath = await manager.GetAsync(uri);

        Assert.AreEqual(imagePath, returnedPath);
        CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, await File.ReadAllBytesAsync(imagePath));
        Assert.IsTrue(conditionalHeaderSent);
        Assert.AreEqual(2, requests);
        CollectionAssert.AreEqual(
            new[]
            {
                AvatarCacheManagerEventKind.RequestStarted,
                AvatarCacheManagerEventKind.Revalidating,
                AvatarCacheManagerEventKind.NotModified
            },
            events
        );
    }

    [TestMethod]
    public async Task ExpiredCacheWithNewResponse_ReportsUpdatedEvent()
    {
        int requests = 0;
        List<AvatarCacheManagerEventKind> events = [];
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(requests == 1 ? [1, 2, 3] : [4, 5, 6])
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.Zero };
            response.Headers.ETag = new EntityTagHeaderValue($"\"avatar-v{requests}\"");
            return response;
        }));
        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/updated-avatar");

        string imagePath = await manager.GetAsync(uri);
        await manager.GetAsync(uri);

        CollectionAssert.AreEqual(new byte[] { 4, 5, 6 }, await File.ReadAllBytesAsync(imagePath));
        CollectionAssert.AreEqual(
            new[]
            {
                AvatarCacheManagerEventKind.RequestStarted,
                AvatarCacheManagerEventKind.Revalidating,
                AvatarCacheManagerEventKind.Updated
            },
            events
        );
    }

    [TestMethod]
    public async Task TransientStatus_RetriesWithBackoffAndEventuallyCachesImage()
    {
        int requests = 0;
        List<AvatarCacheManagerEventKind> events = [];
        List<TimeSpan> delays = [];
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            if (requests < 3)
            {
                HttpResponseMessage unavailable = new(HttpStatusCode.ServiceUnavailable);
                if (requests == 1)
                    unavailable.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(7));
                return unavailable;
            }

            return new(HttpStatusCode.OK) { Content = new ByteArrayContent([7, 8, 9]) };
        }));
        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind),
            DelayAsync = delay =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            }
        });

        string imagePath = await manager.GetAsync(new Uri("https://example.test/avatar"));

        Assert.AreEqual(3, requests);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(2) }, delays);
        CollectionAssert.AreEqual(new byte[] { 7, 8, 9 }, await File.ReadAllBytesAsync(imagePath));
        CollectionAssert.AreEqual(new[] { AvatarCacheManagerEventKind.RequestStarted }, events);
    }

    [TestMethod]
    public async Task ConcurrentRequestsForSameUri_ShareOneHttpRequest()
    {
        int requests = 0;
        TaskCompletionSource requestStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseResponse = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient client = new(new DelegateHandler(async _ =>
        {
            Interlocked.Increment(ref requests);
            requestStarted.SetResult();
            await releaseResponse.Task;
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([13, 14, 15])
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }));
        AvatarCacheManager manager = new(cacheDirectory, client);
        Uri uri = new("https://example.test/shared-avatar");

        Task<string> first = manager.GetAsync(uri);
        await requestStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<string> second = manager.GetAsync(uri);
        releaseResponse.SetResult();

        Assert.AreEqual(await first, await second);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public async Task ClientError_DoesNotRetry()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            return new(HttpStatusCode.NotFound);
        }));
        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            DelayAsync = _ => Task.CompletedTask
        });

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public async Task LegacyCache_MigratesImageAndMetadataWithoutHttpRequest()
    {
        Directory.CreateDirectory(cacheDirectory);
        List<AvatarCacheManagerEventKind> events = [];
        Uri uri = new("https://example.test/legacy-avatar");
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri));
        string imagePath = Path.Combine(cacheDirectory, Convert.ToHexString(digest[..8]) + ".png");
        string legacyImagePath = Path.Combine(cacheDirectory, "42.png");
        byte[] imageBytes = [10, 11, 12];
        await File.WriteAllBytesAsync(legacyImagePath, imageBytes);

        var state = new
        {
            id = 43,
            clone = new Dictionary<string, object>
            {
                [uri.AbsoluteUri] = new
                {
                    FetchTime = DateTime.UtcNow,
                    FileName = "42.png",
                    CacheControlMaxAge = TimeSpan.FromMinutes(5),
                    LastModified = (DateTimeOffset?)null,
                    ETag = "\"legacy\""
                }
            }
        };
        await File.WriteAllTextAsync(Path.Combine(cacheDirectory, ".json"), JsonSerializer.Serialize(state));
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            return new(HttpStatusCode.InternalServerError);
        }));

        AvatarCacheManager manager = new(cacheDirectory, client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        string resultPath = await manager.GetAsync(uri);

        Assert.AreEqual(imagePath, resultPath);
        CollectionAssert.AreEqual(imageBytes, await File.ReadAllBytesAsync(imagePath));
        Assert.IsFalse(File.Exists(legacyImagePath));
        Assert.IsFalse(File.Exists(Path.Combine(cacheDirectory, ".json")));
        Assert.AreEqual(0, requests);
        CollectionAssert.AreEqual(
            new[]
            {
                AvatarCacheManagerEventKind.MigrationStarted,
                AvatarCacheManagerEventKind.MigrationCompleted,
                AvatarCacheManagerEventKind.CacheHit
            },
            events
        );
    }

    private sealed class DelegateHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> send;

        public DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
            => this.send = request => Task.FromResult(send(request));

        public DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
            => this.send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request);
    }
}
