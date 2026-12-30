# 自动化测试

`source/MiaoNet.UnitTest` 使用 MSTest，引用服务器并链接部分独立客户端代码。

## 规范

### 认证

`CeleMiaoAuthenticatorTests` 验证有无头衔时的 OAuth 配色、自定义认证限制、连续刷新、重启和重连、兼容未轮换的旧服务、错误分流、日志脱敏和 Bearer 传输。论坛插件中的 `tests/refresh-token.php` 通过隔离存储和实际 OAuth 控制器验证轮换。

### 协议与界面

`ConnectionVersionTest`、`PacketFramingTests`、`RefBinarySerializationTest` 覆盖版本兼容、分帧和基础读写。其余测试包括聊天解析、玩家列表比较、连接代次和桥接行为。

### 渐变和资源

`NameGradientTests` 与 `PacketFramingTests` 覆盖六种组合、首色、截断、非法方向和多人包。独立的 `NameTextureCacheTests` 检查去重、像素预算、清空以及发送者段与正文隔离。

FoF 的 SQLite 测试引导可加载论坛插件的 `tests/integration/TitleSettingsTest.php`，覆盖登录会话、跨徽章选色、无头衔、管理员改色和撤销、同名同色、拒绝未获配色及游戏读取。前端独立测试使用 Node，并以实际 webpack 产物进行浏览器复验。

回归时先绑定一个离屏渲染目标，再请求渐变名称并运行准备阶段。验证队列排空、原目标和视口恢复、文字两端有色差且头像保留原色。另用蔚蓝连接启用论坛 OAuth 的本机服务，检查玩家列表在首帧后能显示完整渐变。

## 验证边界

单元测试不能替代客户端模组编译、真实字体渲染、Flarum 扩展构建或隔离论坛的接口测试。
