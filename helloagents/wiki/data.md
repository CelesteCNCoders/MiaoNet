# 数据模型

## 游戏资料与凭据

| 模型 | 关键字段 | 约束 |
| --- | --- | --- |
| `PlayerInfo` | AuthID、Name、Prefix、AvatarUrl、Color、Gradient | 0.6 按此顺序编码，纯色及渐变首色均为 RGBA 四字节 |
| `TokenObject` | AccessToken、RefreshToken、ExpiredDateTime | 服务端序列化后加密回传，客户端持有不透明数据 |
| `AvatarCache.CacheInfo` | FetchTime、FileName、CacheControlMaxAge、LastModified、ETag、PngLength、PngWriteTime | URI 为索引键，元数据落在头像缓存目录的 `.json` |

## 0.6 名称编码

首色之后的模式字节为 0 时结束。1 表示横向，2 表示纵向。渐变继续写入总色数 2 至 4 和余下 1 至 3 个 RGB 三字节，不重复首色。渐变不透明，显示透明度由各界面控制。首色透明、模式或个数非法、字节不足时拒绝渐变包。与 0.5.3 相比，每份纯色资料增加 1 字节，渐变增加 5、8 或 11 字节。

## 论坛

- `users.prefix`、`users.color` 是最长 255 字符的可空字符串，颜色默认白色。设置控制器把三位或六位十六进制色规范化为大写六位。
- `UserBadge` 通过用户 ID 和徽章关系提供名称及 `background_color`。用户选择头衔，服务器计算 `users.color` 快照。设置接口与游戏均以当前已获徽章为准，旧颜色不会覆盖徽章配色。
- `oauth_refresh_tokens` 存储刷新令牌、客户端、用户、过期时间与范围。`Storage` 在数据库时间与 Unix 时间之间转换。

渐变用单个竖线分隔方向和色标。示例 `H|#FF0000|#00FF00` 为横向，`V|#FF0000|#00FF00|#0000FF` 为纵向。色标必须为六位十六进制 RGB，区分顺序且可重复，存储前统一转大写。最大长度 33，符合 `background_color` 的 50 字符限制，无需新增数据库列。
