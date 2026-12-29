using MiaoNet.Shared;

namespace MiaoNet.Server;

public sealed class CustomAuthenticator : IMiaoAuthenticator
{
    public async Task<AuthenticationResult> AuthenticateAsync(byte[] authenticationData, bool isAuthorize, CancellationToken cancellationToken)
    {
        // 自定义认证由客户端提供资料，没有论坛徽章授权。丢弃自行附带的渐变。
        RefBinaryReader reader = new(authenticationData);
        PlayerInfo info = reader.Read<PlayerInfo>();
        if (info.Gradient is not null)
            info = new(info.AuthID, info.Name, info.Prefix, info.AvatarUrl, Color.White);

        return new AuthenticationResult(AuthenticationResultType.Success, info, null);
    }
}
