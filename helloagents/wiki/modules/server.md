# MiaoNet 服务端

`source/MiaoNet.Server` 使用 .NET Generic Host 承载联机、管理和桥接服务。

## 规范

### 玩家连接

`MiaoServerService.Handshake` 校验版本并调用认证器，检查临时冻结后发送确认。主服务组织频道、在线玩家初始包、进入与离开通知。

### 身份认证

`CeleMiaoAuthenticator` 区分授权码和既有凭据。访问令牌过期时执行刷新，读取论坛用户信息后构造 `PlayerInfo`。通过单次请求的 Bearer 头读取资料。`NameGradient.Parse` 接受三位或六位十六进制纯色以及横向、纵向渐变，非法或缺失时回退白色。缺少头衔的渐变回退白色。`CustomAuthenticator` 不能验证徽章，丢弃自定义资料中的渐变。

### 运维与桥接

`Http/MiaoHttpService` 负责状态、指标、受保护接口和管理面板。`MinecraftBridgeService` 把虚拟玩家映射到在线状态，加入消息也依赖共享资料模型。

## 令牌轮换

旧论坛刷新时删除原令牌而未签发替代值，下一次刷新会返回 400。新版优先使用轮换后的值，仅当服务端未返回刷新字段时兼容原值。客户端在握手成功时按代次排队写回加密凭据，无需等待初始包。失效凭据提示重新授权，配置和网络故障不清空凭据。日志仅记录白名单错误码、阶段和状态。详见 [论坛集成](forum.md)。
