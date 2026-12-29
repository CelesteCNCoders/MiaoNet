using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MiaoNet.Shared;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiaoNet.Server;

public sealed partial class CeleMiaoAuthenticator : IMiaoAuthenticator
{
    private readonly ILogger<CeleMiaoAuthenticator> logger;
    private readonly JsonSerializerOptions jsonSerializerOptions;
    private readonly HttpClient httpClient;
    private readonly string clientID, clientSecret;

    private readonly SymmetricAlgorithm alg;

    public const string BaseAddress = "https://bbs.celemiao.com";
    public const string EndPointCodeAuth = "oauth/token";
    public const string EndPointAuth = "api/celeste/user?access_token=";

    public CeleMiaoAuthenticator(IOptions<AuthenticationOptions> options, ILogger<CeleMiaoAuthenticator> logger)
        : this(options, logger, new HttpClient())
    {
    }

    internal CeleMiaoAuthenticator(
        IOptions<AuthenticationOptions> options,
        ILogger<CeleMiaoAuthenticator> logger,
        HttpClient httpClient
    )
    {
        var authOptions = options.Value;
        clientID = authOptions.ClientID;
        clientSecret = authOptions.ClientSecret;

        alg = GetAes(Encoding.UTF8.GetBytes(authOptions.EncryptionPassword), "MiaoNetServer.TokenSalt"u8.ToArray());

        this.logger = logger;
        jsonSerializerOptions = new()
        {
            // blame bbs
            NumberHandling = JsonNumberHandling.AllowReadingFromString
        };
        this.httpClient = httpClient;
        // TODO add version info
        string ua = "MiaoNet.Server.CeleMiaoAuthenticator";
        logger.LogInformation(AppEvents.Auth, "Using User-Agent \"{ua}\"", ua);
        httpClient.BaseAddress = new Uri(BaseAddress);
        httpClient.DefaultRequestHeaders.Add("User-Agent", ua);

        static Aes GetAes(byte[] password, byte[] salt)
        {
            var aes = Aes.Create();
            Span<byte> keyAndIV = stackalloc byte[32 + 16];
            Rfc2898DeriveBytes.Pbkdf2(password, salt, keyAndIV, 1000, HashAlgorithmName.SHA512);
            aes.Key = keyAndIV[0..32].ToArray();
            aes.IV = keyAndIV[32..(32 + 16)].ToArray();
            return aes;
        }
    }

    public async Task<AuthenticationResult> AuthenticateAsync(byte[] data, bool isAuthorize, CancellationToken token)
    {
        string grant = isAuthorize ? "authorization_code" : "refresh_token";
        try
        {
            var fields = new Dictionary<string, string>
            {
                ["client_id"] = clientID,
                ["client_secret"] = clientSecret,
                ["grant_type"] = grant
            };
            if (isAuthorize)
            {
                fields["code"] = Encoding.UTF8.GetString(data);
                fields["redirect_uri"] = "http://localhost:21472/auth";
            }
            else
            {
                byte[] decrypted;
                try
                {
                    decrypted = alg.DecryptCbc(data, alg.IV);
                }
                catch (CryptographicException)
                {
                    return new(AuthenticationResultType.InvalidTokenData);
                }
                var previous = RefBinarySerialization.Deserialize<TokenObject>(decrypted);
                if (DateTime.UtcNow < previous.ExpiredDateTime)
                    return await AuthenticateByTokenAsync(previous.AccessToken, token);
                if (string.IsNullOrWhiteSpace(previous.RefreshToken))
                    return new(AuthenticationResultType.InvalidTokenData);
                fields["refresh_token"] = previous.RefreshToken;
            }

            using var response = await httpClient.PostAsJsonAsync(EndPointCodeAuth, fields, token);
            var body = await response.Content.ReadFromJsonAsync<JsonObject>(jsonSerializerOptions, token);
            if (!response.IsSuccessStatusCode || body is null || body.ContainsKey("error"))
                return OAuthFailure(grant, response.StatusCode, body?["error"]?.GetValue<string>());

            var issued = (response.Headers.Date ?? DateTimeOffset.UtcNow).UtcDateTime;
            TokenObject next;
            if (isAuthorize)
            {
                var initial = body.Deserialize<BbsOAuth2TokenResult>(jsonSerializerOptions)!;
                next = new(initial.AccessToken, initial.RefreshToken, issued.AddSeconds(initial.ExpiresIn));
            }
            else
            {
                var refreshed = body.Deserialize<BbsOAuth2RefreshedTokenResult>(jsonSerializerOptions)!;
                // 只有明确未提供轮换字段的旧服务，才沿用原刷新令牌。
                string? refresh = body.ContainsKey("refresh_token") ? refreshed.RefreshToken : fields["refresh_token"];
                if (string.IsNullOrWhiteSpace(refresh))
                    return new(AuthenticationResultType.InternalServerError);
                next = new(refreshed.AccessToken, refresh, issued.AddSeconds(refreshed.ExpiresIn));
            }

            if (string.IsNullOrWhiteSpace(next.AccessToken) || string.IsNullOrWhiteSpace(next.RefreshToken))
                return new(AuthenticationResultType.InternalServerError);

            AuthenticationResult result = await AuthenticateByTokenAsync(next.AccessToken, token);
            if (result.Type != AuthenticationResultType.Success)
                return result;

            var payload = RefBinarySerialization.Serialize(next, 80);
            return new(result.Type, result.PlayerInfo, alg.EncryptCbc(payload, alg.IV));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // 异常消息可能包含令牌请求地址或论坛响应原文。
            logger.LogError(AppEvents.Auth, "论坛认证失败，阶段 {Grant}，异常类型 {ErrorType}", grant, e.GetType().Name);
            return new(AuthenticationResultType.InternalServerError);
        }
    }

    private AuthenticationResult OAuthFailure(string stage, System.Net.HttpStatusCode status, string? error)
    {
        string safeError = error switch
        {
            "invalid_grant" or "invalid_token" or "invalid_client" or "invalid_request" or
            "invalid_scope" or "unauthorized_client" or "unsupported_grant_type" => error,
            _ => "unknown"
        };
        logger.LogWarning(AppEvents.Auth, "论坛认证失败，阶段 {Stage}，HTTP {Status}，错误 {Error}",
            stage, (int)status, safeError);
        return new((int)status < 500 && safeError is "invalid_grant" or "invalid_token"
            ? AuthenticationResultType.InvalidTokenData
            : AuthenticationResultType.InternalServerError);
    }

    private async Task<AuthenticationResult> AuthenticateByTokenAsync(string accessToken, CancellationToken token)
    {
        using var response = await httpClient.GetAsync($"{EndPointAuth}{Uri.EscapeDataString(accessToken)}", token);
        var body = await response.Content.ReadFromJsonAsync<JsonObject>(jsonSerializerOptions, token);
        if (!response.IsSuccessStatusCode || body is null || body.ContainsKey("error"))
            return OAuthFailure("profile", response.StatusCode, body?["error"]?.GetValue<string>());

        var result = body.Deserialize<BbsAuthResult>(jsonSerializerOptions)!;
        if (result.SuspendedUntil is not null && result.SuspendedUntil.Value > DateTime.UtcNow)
        {
            return new AuthenticationResult(
                AuthenticationResultType.Suspended,
                new SuspensionInfo(result.UserName, result.SuspendReason, result.SuspendMessage, result.SuspendedUntil.Value)
            );
        }

        if (result.Color is not { Length: 7 } || result.Color[0] != '#' || !TryParseHexColor(result.Color.AsSpan(1), out Color color))
            color = Color.White;

        return new AuthenticationResult(
            AuthenticationResultType.Success,
            new PlayerInfo(result.ID, result.UserName, result.Prefix ?? string.Empty, result.AvatarUrl ?? string.Empty, color),
            null
        );
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryParseHexColor(ReadOnlySpan<char> hexSpan, out Color color)
    {
        int r1 = GetHexVal(hexSpan[0]);
        int r2 = GetHexVal(hexSpan[1]);
        int g1 = GetHexVal(hexSpan[2]);
        int g2 = GetHexVal(hexSpan[3]);
        int b1 = GetHexVal(hexSpan[4]);
        int b2 = GetHexVal(hexSpan[5]);

        if ((r1 | r2 | g1 | g2 | b1 | b2) == -1)
        {
            color = default;
            return false;
        }

        byte r = (byte)((r1 << 4) | r2);
        byte g = (byte)((g1 << 4) | g2);
        byte b = (byte)((b1 << 4) | b2);

        color = new Color(r, g, b, 255);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int GetHexVal(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'A' and <= 'F' => c - 'A' + 10,
        >= 'a' and <= 'f' => c - 'a' + 10,
        _ => -1
    };
}
