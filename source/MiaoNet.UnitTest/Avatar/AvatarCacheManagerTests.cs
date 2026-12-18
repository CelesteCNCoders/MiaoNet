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
                Content = new ByteArrayContent(CreatePng(1))
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }));
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/avatar");

        string firstPath = await manager.GetAsync(uri);
        string secondPath = await manager.GetAsync(uri);

        Assert.AreEqual(firstPath, secondPath);
        CollectionAssert.AreEqual(CreatePng(1), await File.ReadAllBytesAsync(firstPath));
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
                    Content = new ByteArrayContent(CreatePng(4))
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
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/avatar");

        string imagePath = await manager.GetAsync(uri);
        string returnedPath = await manager.GetAsync(uri);

        Assert.AreEqual(imagePath, returnedPath);
        CollectionAssert.AreEqual(CreatePng(4), await File.ReadAllBytesAsync(imagePath));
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
                Content = new ByteArrayContent(CreatePng((byte)(requests == 1 ? 1 : 4)))
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.Zero };
            response.Headers.ETag = new EntityTagHeaderValue($"\"avatar-v{requests}\"");
            return response;
        }));
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind)
        });
        Uri uri = new("https://example.test/updated-avatar");

        string imagePath = await manager.GetAsync(uri);
        await manager.GetAsync(uri);

        CollectionAssert.AreEqual(CreatePng(4), await File.ReadAllBytesAsync(imagePath));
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

            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(CreatePng(7)) };
        }));
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            Event = cacheEvent => events.Add(cacheEvent.Kind),
            DelayAsync = (delay, _) =>
            {
                delays.Add(delay);
                return Task.CompletedTask;
            }
        });

        string imagePath = await manager.GetAsync(new Uri("https://example.test/avatar"));

        Assert.AreEqual(3, requests);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(2) }, delays);
        CollectionAssert.AreEqual(CreatePng(7), await File.ReadAllBytesAsync(imagePath));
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
                Content = new ByteArrayContent(CreatePng(13))
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }));
        AvatarCacheManager manager = CreateManager(client);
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
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            DelayAsync = (_, _) => Task.CompletedTask
        });

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public async Task UnsafeUrl_IsRejectedBeforeHttpRequest()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(CreatePng(1)) };
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("http://example.test/avatar")));

        Assert.AreEqual(0, requests);
    }

    [TestMethod]
    public async Task PrivateAddress_IsRejectedBeforeHttpRequest()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(CreatePng(1)) };
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://127.0.0.1/avatar")));

        Assert.AreEqual(0, requests);
    }

    [TestMethod]
    public async Task MixedDnsResults_AreRejectedBeforeHttpRequest()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(CreatePng(1)) };
        }));
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            ResolveHostAsync = (_, _) => Task.FromResult(new[]
            {
                IPAddress.Parse("1.1.1.1"),
                IPAddress.Parse("10.0.0.1")
            })
        });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(0, requests);
    }

    [TestMethod]
    public async Task RedirectToHttp_IsRejected()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage redirect = new(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri("http://example.test/unsafe.png");
            return redirect;
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public async Task RedirectToPrivateHost_IsRejectedBeforeSecondRequest()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage redirect = new(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri("https://127.0.0.1/private.png");
            return redirect;
        }));
        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
        {
            ResolveHostAsync = (host, _) => Task.FromResult(new[]
            {
                IPAddress.TryParse(host, out IPAddress? address) ? address : IPAddress.Parse("1.1.1.1")
            })
        });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    public async Task RedirectChain_IsLimited()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage redirect = new(HttpStatusCode.Redirect);
            redirect.Headers.Location = new Uri($"https://redirect{requests}.example/avatar");
            return redirect;
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/avatar")));

        Assert.AreEqual(AvatarDownloadPolicy.MaxRedirects + 1, requests);
    }

    [TestMethod]
    public async Task OversizedResponse_IsRejectedAndNotCached()
    {
        int requests = 0;
        using HttpClient client = new(new DelegateHandler(_ =>
        {
            requests++;
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(new byte[AvatarDownloadPolicy.MaxDownloadBytes + 1])
            };
            response.Headers.CacheControl = new() { MaxAge = TimeSpan.FromMinutes(5) };
            return response;
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/large-avatar")));

        Assert.AreEqual(1, requests);
        Assert.IsEmpty(Directory.GetFiles(cacheDirectory, "*.png"));
    }

    [TestMethod]
    public async Task OversizedStreamingResponseWithoutLength_IsRejectedWhenRead()
    {
        using HttpClient client = new(new DelegateHandler(_ => new(HttpStatusCode.OK)
        {
            Content = new StreamingContent(AvatarDownloadPolicy.MaxDownloadBytes + 1)
        }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/chunked-avatar")));

        Assert.IsEmpty(Directory.GetFiles(cacheDirectory, "*.png"));
    }

    [TestMethod]
    public async Task InvalidImage_IsRejectedAndNotCached()
    {
        using HttpClient client = new(new DelegateHandler(_ =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent("not an image"u8.ToArray()) }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/not-image")));

        Assert.IsEmpty(Directory.GetFiles(cacheDirectory, "*.png"));
    }

    [TestMethod]
    public async Task ImageDimensionsOverLimit_AreRejectedAndNotCached()
    {
        using HttpClient client = new(new DelegateHandler(_ =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(CreatePng(1, AvatarDownloadPolicy.MaxImageDimension + 1)) }));
        AvatarCacheManager manager = CreateManager(client);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => manager.GetAsync(new Uri("https://example.test/large-dimensions")));

        Assert.IsEmpty(Directory.GetFiles(cacheDirectory, "*.png"));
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
        byte[] imageBytes = CreatePng(10);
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

        AvatarCacheManager manager = CreateManager(client, new AvatarCacheManagerCallbacks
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

    private sealed class StreamingContent(int length) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => stream.WriteAsync(new byte[length]).AsTask();

        protected override bool TryComputeLength(out long computedLength)
        {
            computedLength = 0;
            return false;
        }
    }

    private AvatarCacheManager CreateManager(HttpClient client, AvatarCacheManagerCallbacks callbacks = default)
        => new(cacheDirectory, client, callbacks with
        {
            ResolveHostAsync = callbacks.ResolveHostAsync ?? ((host, _) => Task.FromResult(new[]
            {
                IPAddress.TryParse(host, out IPAddress? address) ? address : IPAddress.Parse("1.1.1.1")
            }))
        });

    private static byte[] CreatePng(byte marker)
        => CreatePng(marker, 1);

    private static byte[] CreatePng(byte marker, int height)
    {
        byte[] data = new byte[25];
        new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.CopyTo(data, 0);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(16, 4), 1);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(20, 4), height);
        data[24] = marker;
        return data;
    }
}
