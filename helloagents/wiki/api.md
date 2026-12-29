# 接口手册

## 论坛接口

| 方法与路径 | 访问方式 | 输入与输出 |
| --- | --- | --- |
| POST `/oauth/token` | OAuth 客户端凭据 | 授权码或刷新令牌换取访问令牌、有效期和新的刷新令牌。刷新成功即撤销旧值 |
| GET `/api/celeste/user` | 已认证用户，游戏使用 OAuth Bearer 请求头 | ID、用户名、头像 URL、邮箱确认状态、头衔、颜色、封禁标记 |
| GET `/api/celeste/user/title-settings` | 已登录论坛会话 | 当前头衔、只读配色、名称列表 `prefixOptions` 和配对的 `titleOptions` |
| PATCH `/api/celeste/user` | 同上 | `data.attributes` 仅接受 `prefix`，返回服务器计算的配色和候选头衔 |

设置接口拒绝 Authorization 请求头和查询中的访问令牌。无权限与选项不合法分别由 Flarum 权限异常、校验异常处理。用户信息和设置响应禁用缓存。

### 徽章与配色

- FoF Badges 创建与编辑沿用 `backgroundColor`，图标色仍然为纯色。服务器按[数据约定](data.md)校验，拒绝任意 CSS。
- `titleOptions` 中每项包含 `prefix` 和只读的 `color`，用于设置页预览。只有已获徽章能提供渐变，用户组仅保留纯色。空头衔或 `prefix: null` 清除头衔并恢复白色。提交任何颜色字段均返回 422。在登录时重新查询最新授权，不依据用户表里的旧颜色。
- 游戏只读取资料。OAuth 资源范围需允许 GET `/api/celeste/user`，可见字段至少包含 `id`、`username`、`avatar_url`、`prefix`、`color` 及 `is_email_confirmed`。检查代理是否转发 `Authorization`。
- `invalid_grant` 或 `invalid_token` 表示凭据失效。配置、网络、非 JSON 响应和服务器异常不作为凭据过期处理。

## 游戏服务端

- `/status` 和 `/metrics` 提供运行状态与指标。
- `/player`、`/gc` 和 POST `/announce` 进入管理令牌检查路径。部署时配置独立 API 令牌。
- 管理面板通过 `/admin/login` 登录，`/admin/api/` 使用管理会话。其授权路径独立于玩家登录。
- 游戏二进制握手和包结构见 [共享协议](modules/protocol.md)。
