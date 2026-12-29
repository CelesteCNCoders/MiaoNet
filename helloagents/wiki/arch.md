# 架构设计

## 当前架构

```mermaid
flowchart LR
    Game[Everest 客户端] --> Link[ClientShared]
    Mock[模拟客户端] --> Link
    Link -->|TLS 与共享协议| Server[MiaoNet.Server]
    Server -->|换取与刷新令牌| OAuth[oauth-center]
    Server -->|读取玩家资料| Celeste[flaurm-celeste-net]
    Celeste -->|已获得的徽章| Badges[FoF Badges]
    Game -->|HTTP 头像请求| Assets[头像资源]
    Game --> UI[聊天组件与游戏界面]
```

## 数据流

1. 服务器先按 `Connection.IsVersionCompatible` 检查版本，再处理认证。服务端以论坛返回的身份资料构造 `PlayerInfo`。
2. `HandshakeAckData` 传回认证状态和可选的更新凭据。`PacketClientInitial` 提供本人、频道和已有玩家，后来的玩家通过 `PacketPlayerJoined` 同步。
3. 客户端从玩家资料取头像 URL，下载后在主线程创建纹理。客户端在场景绘制前按字形范围生成名称纹理，绘制时单独处理头像、描边与透明度。
4. 论坛只保存由用户选择的头衔和服务端计算的配色快照。游戏读取时以对应已获徽章为准。当前服务器在认证时读取资料，未实现论坛改动的实时推送。

## 重大架构决策

- ADR-001 统一使用 0.6 协议，在每份玩家资料中直接编码配色，0.5 不可混连。
- ADR-002 论坛沿用原有颜色列，以有限的方向和十六进制色标表达渐变。服务端对无效值回退到白色，前端只生成固定方向的线性渐变。
- ADR-003 玩家不能指定颜色。登录时按已获徽章的当前背景重新解析渐变，调试登录不接受客户端传入的渐变。
- 见[方案及实施记录](../history/2026-12/202612292011_avatar_oauth_badge_gradients/how.md)。
