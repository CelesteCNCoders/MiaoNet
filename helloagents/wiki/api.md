# 接口手册

## 论坛接口

| 方法与路径 | 访问方式 | 输入与输出 |
| --- | --- | --- |
| POST `/oauth/token` | OAuth 客户端凭据 | 授权码或刷新令牌换取访问令牌、有效期和新的刷新令牌。刷新成功即撤销旧值 |
| GET `/api/celeste/user` | 已认证用户，游戏使用 OAuth Bearer 请求头 | ID、用户名、头像 URL、邮箱确认状态、头衔、颜色、封禁标记 |
| GET `/api/celeste/user/title-settings` | 已登录论坛会话 | 生效的 `prefix`、`color`、`colorSource`，头衔与配色候选列表 |
| PATCH `/api/celeste/user` | 同上 | `data.attributes` 可分别更新头衔和配色，返回重新核验的设置 |

设置接口拒绝 Authorization 请求头和查询中的访问令牌。无权限与选项不合法分别由 Flarum 权限异常、校验异常处理。用户信息和设置响应禁用缓存。

### 徽章与配色

- FoF Badges 创建与编辑沿用 `backgroundColor`，图标色仍然为纯色。服务器按[数据约定](data.md)校验，拒绝任意 CSS。
- `titleOptions` 每项为 `prefix` 和默认 `color`。`colorSources` 每项为 `source`、`name` 和 `color`。简表 `prefixOptions` 和 `colorOptions` 仅含去重后的可用名称和颜色。只有已获徽章能提供渐变，已加入的可见组提供纯色。
- `prefix` 传空字符串或 `null` 可清除头衔。`colorSource` 传当前账号列表里的来源标识，如 `badge:42`、`group:50`，传 `null` 表示跟随头衔。只改其中一项时保留另一项的有效选择。有独立配色且无头衔时，游戏资料返回空头衔及授权颜色。
- 兼容旧参数 `color`，规范化后必须匹配本人的有效来源，同色取首项，`null` 表示跟随。与 `colorSource` 同传、无字段、包含额外字段、类型错误或无权使用任一选项时，返回 422 且不写入。游戏和设置接口均忽略旧颜色快照。
- 游戏只读取资料。OAuth 资源范围需允许 GET `/api/celeste/user`，可见字段至少包含 `id`、`username`、`avatar_url`、`prefix`、`color` 及 `is_email_confirmed`。检查代理是否转发 `Authorization`。
- `invalid_grant` 或 `invalid_token` 表示凭据失效。配置、网络、非 JSON 响应和服务器异常不作为凭据过期处理。

## 游戏服务端

- `/status` 和 `/metrics` 提供运行状态与指标。
- `/player`、`/gc` 和 POST `/announce` 进入管理令牌检查路径。部署时配置独立 API 令牌。
- 管理面板通过 `/admin/login` 登录，`/admin/api/` 使用管理会话。其授权路径独立于玩家登录。
- 游戏二进制握手和包结构见 [共享协议](modules/protocol.md)。
