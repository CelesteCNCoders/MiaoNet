using System.Net;
using System.Text;
using System.Text.Json;
using MiaoNet.Server;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MiaoNet.UnitTest;

[TestClass]
public sealed class CeleMiaoAuthenticatorTests
{
    [TestMethod]
    [DataRow("Star")]
    [DataRow("")]
    public async Task CustomAuthenticationCannotProvideBadgeGradients(string prefix)
    {
        var (first, gradient) = NameGradient.Parse("H|#FF0000|#0000FF");
        var forged = new PlayerInfo(-1, "local", prefix, "", first, gradient);
        var result = await new CustomAuthenticator().AuthenticateAsync(
            RefBinarySerialization.Serialize(forged), false, default);
        Assert.IsNotNull(result.PlayerInfo);
        Assert.IsNull(result.PlayerInfo.Gradient);
        Assert.AreEqual(Color.White, result.PlayerInfo.Color);
        Assert.AreEqual(forged.DisplayName, result.PlayerInfo.DisplayName);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public async Task ForumGradientCanBeUsedWithoutATitle(string? prefix)
    {
        using var http = new HttpClient(new OAuthHandler { Prefix = prefix });
        var authenticator = new CeleMiaoAuthenticator(CreateOptions(), NullLogger<CeleMiaoAuthenticator>.Instance, http);
        var result = await authenticator.AuthenticateAsync("code"u8.ToArray(), true, default);
        Assert.IsNotNull(result.PlayerInfo);
        Assert.AreEqual("OAuth tester", result.PlayerInfo.DisplayName);
        Assert.AreEqual(string.Empty, result.PlayerInfo.Prefix);
        Assert.AreEqual(new Color(0x12, 0x34, 0x56), result.PlayerInfo.Color);
        Assert.AreEqual(GradientDirection.Vertical, result.PlayerInfo.Gradient?.Direction);
        Assert.AreEqual(3, result.PlayerInfo.Gradient?.Stops.Length);
    }

    [TestMethod]
    public async Task RefreshedTokenDataCanAuthenticateAgainWithoutAnotherRefresh()
    {
        var handler = new OAuthHandler();
        using var httpClient = new HttpClient(handler);
        var authenticator = new CeleMiaoAuthenticator(
            CreateOptions(),
            NullLogger<CeleMiaoAuthenticator>.Instance,
            httpClient
        );

        AuthenticationResult initialResult = await authenticator.AuthenticateAsync(
            Encoding.UTF8.GetBytes("authorization-code"),
            isAuthorize: true,
            CancellationToken.None
        );

        Assert.AreEqual(AuthenticationResultType.Success, initialResult.Type);
        Assert.IsNotNull(initialResult.TokenData);
        Assert.IsNotNull(initialResult.PlayerInfo);
        Assert.AreEqual(new Color(0x12, 0x34, 0x56), initialResult.PlayerInfo.Color);
        Assert.AreEqual(GradientDirection.Vertical, initialResult.PlayerInfo.Gradient?.Direction);
        Assert.AreEqual(3, initialResult.PlayerInfo.Gradient?.Stops.Length);

        AuthenticationResult refreshResult = await authenticator.AuthenticateAsync(
            initialResult.TokenData,
            isAuthorize: false,
            CancellationToken.None
        );

        Assert.AreEqual(AuthenticationResultType.Success, refreshResult.Type);
        Assert.IsNotNull(refreshResult.TokenData);
        CollectionAssert.AreNotEqual(initialResult.TokenData, refreshResult.TokenData);

        AuthenticationResult reconnectResult = await authenticator.AuthenticateAsync(
            refreshResult.TokenData,
            isAuthorize: false,
            CancellationToken.None
        );

        Assert.AreEqual(AuthenticationResultType.Success, reconnectResult.Type);
        Assert.AreEqual("refreshed-access-token", handler.LastAuthenticatedAccessToken);
        Assert.AreEqual(1, handler.RefreshRequestCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task SuccessiveExpirationsUseLatestSessionAcrossRestarts(bool rotate)
    {
        var handler = new OAuthHandler { ExpireFirstRefresh = true, Rotate = rotate };
        using var http = new HttpClient(handler, disposeHandler: false);
        var authenticator = new CeleMiaoAuthenticator(CreateOptions(), NullLogger<CeleMiaoAuthenticator>.Instance, http);
        var initial = await authenticator.AuthenticateAsync("code"u8.ToArray(), true, default);
        Assert.IsNotNull(initial.TokenData);
        var first = await authenticator.AuthenticateAsync(initial.TokenData, false, default);
        Assert.IsNotNull(first.TokenData);

        using var newHttp = new HttpClient(handler);
        var restarted = new CeleMiaoAuthenticator(CreateOptions(), NullLogger<CeleMiaoAuthenticator>.Instance, newHttp);
        var second = await restarted.AuthenticateAsync(first.TokenData, false, default);
        Assert.AreEqual(AuthenticationResultType.Success, second.Type);
        Assert.AreEqual(2, handler.RefreshRequestCount);
        Assert.AreEqual(rotate ? "rotated" : "refresh-token", handler.LastRefresh);
        Assert.IsNotNull(second.TokenData);
        var reconnect = await restarted.AuthenticateAsync(second.TokenData, false, default);
        Assert.AreEqual(AuthenticationResultType.Success, reconnect.Type);
        Assert.AreEqual(2, handler.RefreshRequestCount);
    }

    [TestMethod]
    [DataRow(400, "invalid_grant", AuthenticationResultType.InvalidTokenData)]
    [DataRow(400, "invalid_request", AuthenticationResultType.InternalServerError)]
    [DataRow(400, "unauthorized_client", AuthenticationResultType.InternalServerError)]
    [DataRow(401, "invalid_client", AuthenticationResultType.InternalServerError)]
    [DataRow(400, "invalid_scope", AuthenticationResultType.InternalServerError)]
    [DataRow(502, "invalid_grant", AuthenticationResultType.InternalServerError)]
    [DataRow(502, "html", AuthenticationResultType.InternalServerError)]
    [DataRow(200, "empty", AuthenticationResultType.InternalServerError)]
    [DataRow(200, "null", AuthenticationResultType.InternalServerError)]
    public async Task RefreshFailureDoesNotLeakCredentialsOrTriggerRetries(int status, string code, AuthenticationResultType expected)
    {
        var handler = new OAuthHandler
        {
            Failure = new HttpResponseMessage((HttpStatusCode)status)
            {
                Content = new StringContent(code switch
                {
                    "html" => "<html>private-details</html>",
                    "empty" or "null" => JsonSerializer.Serialize(new
                    {
                        access_token = "private-details", token_type = "Bearer", expires_in = 30,
                        refresh_token = code == "empty" ? "" : null
                    }),
                    _ => JsonSerializer.Serialize(new { error = code, error_description = "private-details" })
                }, Encoding.UTF8, "application/json")
            }
        };
        using var http = new HttpClient(handler);
        var log = new RecordingLogger();
        var authenticator = new CeleMiaoAuthenticator(CreateOptions(), log, http);
        var initial = await authenticator.AuthenticateAsync("code"u8.ToArray(), true, default);
        Assert.IsNotNull(initial.TokenData);
        var result = await authenticator.AuthenticateAsync(initial.TokenData, false, default);
        Assert.AreEqual(expected, result.Type);
        Assert.IsNull(result.TokenData);
        Assert.AreEqual(1, handler.RefreshRequestCount);
        Assert.DoesNotContain("private-details", log.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("client-secret", log.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-token", log.Text, StringComparison.Ordinal);
    }

    private sealed class RecordingLogger : ILogger<CeleMiaoAuthenticator>
    {
        public string Text { get; private set; } = "";
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> format)
            => Text += format(state, exception) + exception;
    }

    private static IOptions<AuthenticationOptions> CreateOptions()
        => Options.Create(new AuthenticationOptions
        {
            ClientID = "client-id",
            ClientSecret = "client-secret",
            EncryptionPassword = "encryption-password"
        });

    private sealed class OAuthHandler : HttpMessageHandler
    {
        public string? Prefix { get; init; } = "Star";
        public bool Rotate { get; init; }
        public bool ExpireFirstRefresh { get; init; }
        public string? LastRefresh { get; private set; }
        public HttpResponseMessage? Failure { get; init; }

        public int RefreshRequestCount { get; private set; }

        public string? LastAuthenticatedAccessToken { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.Method == HttpMethod.Post && request.RequestUri?.AbsolutePath == "/oauth/token")
            {
                Assert.IsNull(request.Headers.Authorization);
                string requestJson = await request.Content!.ReadAsStringAsync(cancellationToken);
                using JsonDocument requestDocument = JsonDocument.Parse(requestJson);
                string grantType = requestDocument.RootElement.GetProperty("grant_type").GetString()!;

                if (grantType == "authorization_code")
                {
                    return JsonResponse("""
                        {
                          "access_token": "initial-access-token",
                          "expires_in": -1,
                          "token_type": "Bearer",
                          "scope": "celeste",
                          "refresh_token": "refresh-token"
                        }
                        """);
                }

                Assert.AreEqual("refresh_token", grantType);
                LastRefresh = requestDocument.RootElement.GetProperty("refresh_token").GetString();
                Assert.AreEqual(Rotate && RefreshRequestCount > 0 ? "rotated" : "refresh-token", LastRefresh);
                RefreshRequestCount++;
                if (Failure is not null)
                    return Failure;
                if (ExpireFirstRefresh && RefreshRequestCount == 1)
                {
                    var expired = new Dictionary<string, object>
                    {
                        ["access_token"] = "short-lived",
                        ["token_type"] = "Bearer",
                        ["expires_in"] = -1
                    };
                    if (Rotate)
                        expired["refresh_token"] = "rotated";
                    return JsonResponse(JsonSerializer.Serialize(expired));
                }
                return JsonResponse("""
                    {
                      "access_token": "refreshed-access-token",
                      "expires_in": 3600,
                      "token_type": "Bearer",
                      "scope": "celeste"
                    }
                    """);
            }

            if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/api/celeste/user")
            {
                Assert.AreEqual(string.Empty, request.RequestUri.Query);
                Assert.AreEqual("Bearer", request.Headers.Authorization?.Scheme);
                LastAuthenticatedAccessToken = request.Headers.Authorization?.Parameter;
                return JsonResponse(JsonSerializer.Serialize(new
                {
                    id = 42,
                    username = "OAuth tester",
                    is_email_confirmed = 1,
                    prefix = Prefix,
                    color = "V|#123456|#BBAADD|#C0FFEE"
                }));
            }

            Assert.Fail($"Unexpected request: {request.Method} {request.RequestUri}");
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        }

        private static HttpResponseMessage JsonResponse(string json)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            response.Headers.Date = DateTimeOffset.UtcNow;
            return response;
        }
    }
}
