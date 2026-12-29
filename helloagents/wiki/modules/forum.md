# 论坛集成

论坛目录由独立的 Flarum 2 扩展组成。MiaoNet 使用 [接口手册](../api.md) 中的令牌与玩家资料接口。

## 规范

### 头衔设置

`flaurm-celeste-net` 从可见用户组和已获得的 FoF 徽章生成候选，包含个人主页隐藏的已获徽章。头衔读取组名或徽章名，只有对应徽章背景可以产生渐变。可见用户组沿用纯色，无有效来源或清除头衔时恢复白色。

### 徽章与游戏配色

[Small-Miao/badges](https://github.com/Small-Miao/badges/tree/2.x) 保留 Composer 包名 `fof/badges`，开发版本为 `2.x-dev`。管理员可增删和调整 2 至 4 个色标，编辑方向，预览徽章。卡片、弹窗、列表和通知复用固定的渐变样式。所有样式先通过十六进制白名单。

设置页只提交头衔。任意独立颜色字段均被拒绝。`TitleCatalog` 每次从当前已获徽章及可见组解析候选，`NameColor` 规范化格式。沿用现有头衔文字字段，同名时优先取编号最小的已获徽章。游戏与设置接口忽略用户表中原先独立保存的颜色。管理员改色或撤销徽章后，下一次读取即生效。游戏不会收到候选列表。

### 令牌刷新

`oauth-center` 的 `TokenController` 将请求交给 `OAuth.php` 注册的授权类型。`Storage.php` 读写客户端、访问令牌、刷新令牌和授权码。在 bshaffer/oauth2-server-php 1.14.2 中重现第二次刷新返回 400。现同时设置 `always_issue_new_refresh_token` 与 `unset_refresh_token_after_use`。所有消费端都要保存响应中新发的刷新令牌。

## 注意事项

两个本地插件均无 Git 远端，本轮以源码和安装包交付。不要只升级签发方，否则旧消费端可能丢失轮换值。登录凭据已撤销或到期的玩家需重新授权。
