# 任务清单 · MiaoNet 0.6

方案目录为 `helloagents/history/2026-12/202612292011_avatar_oauth_badge_gradients/`。已按用户确认的 0.6 方案执行。详见[实施记录](how.md#实施与验收记录)。MiaoNet 代码路径相对 `source/`，论坛插件路径相对独立的 `Flarum-CelesteMiaoNet/` 工作区。每项按不超过三个代码文件实施，发现更多入口时拆分同类任务。

## 1. 头像独立交付

- [√] 1.1 核对 MiaoNet 工作区和 `origin/wip-alpha` 的最新提交。核对 `MiaoNet.Client.csproj` 拟用解码库的 API、版本、分发许可、CVE 和 Everest 运行兼容性。
- [√] 1.2 在 `MiaoNet.Client/Misc/AvatarImage.cs` 与项目文件中实现限制大小、识别格式、首帧解码与透明 PNG 输出。对应 [头像加载](why.md#头像加载)。
- [√] 1.3 在 `Misc/AvatarManager.cs` 和 `Connection/MiaoNetContext.cs` 补齐旧缓存修复、304 校验、并发写入保护、请求失败和占位图。
- [√] 1.4 在 `MiaoNet.UnitTest/AvatarImageTests.cs`、`AvatarCacheTests.cs` 和测试项目中验证 WebP、伪后缀、透明度、JPEG、PNG、损坏、超限、缓存新鲜度与并发。
- [√] 1.5 运行头像回归、Release 构建和模组依赖检查。同步头像文档，独立提交并推送至 `origin/wip-alpha`，核对远端哈希。该提交不含 0.6 协议变更。

## 2. 个人 Fork 与徽章编辑

- [√] 2.1 核对账号与同名仓库，在 GitHub 创建或复用父仓库匹配的 `Small-Miao/badges`，本地检出 2.x 并保留只用于跟踪的上游地址。记录基线和锁文件。
- [√] 2.2 在 Fork 的 `src/BadgeValidator.php`、颜色解析类和 `src/Api/Resource/BadgeResource.php` 校验背景值，约束方向和颜色数量。对应 [徽章编辑](why.md#徽章编辑)。
- [√] 2.3 在 `js/src/common` 的配色辅助方法、`models/Badge.ts` 和 `admin/components/BadgeEditModal.tsx` 接入模式、方向、顺序、增删色与即时预览。
- [√] 2.4 更新后台列表、编辑样式与语言资源，逐批完成中英文标签、方向说明和键盘操作。
- [√] 2.5 更新 `forum/components/BadgeCard.tsx`、`BadgeModal.tsx`、`BadgeNotification.tsx` 中实际消费背景色的位置。扫描其余使用处，按需拆分批次。
- [√] 2.6 扩展 `tests/integration/api/CreateBadgeTest.php` 和编辑、校验测试，核查六种组合、纯色回退、非法 CSS、无权修改、重开回显。运行 PHP 测试、类型检查和前端生产构建。
- [√] 2.7 验证 Composer 以 `fof/badges` 解析 Fork 的 2.x 版本，记录分支、提交与安装方法。确认打包内容后推送个人 Fork 并比对远端。

## 3. OAuth 连续刷新

- [√] 3.1 备份两个无 Git 元数据的论坛扩展，记录修改前文件清单。使用本地隔离环境核对实际 OAuth 依赖和请求解析，复现 [令牌连续刷新](why.md#令牌连续刷新) 的故障条件。
- [√] 3.2 在 `oauth-center/src/OAuth.php` 显式启用轮换。在隔离测试中验证新值可用、旧值失效、到期和客户端归属检查。若首轮失败，按脱敏错误码核查授权配置与请求格式。
- [√] 3.3 修改 `MiaoNet.Server/Server/Authentication/CeleMiaoAuthenticator.cs` 和 `OAuth2RefreshedTokenResult.cs`，保存新刷新令牌，区分 OAuth、HTTP、超时和解析失败。
- [√] 3.4 在客户端 `MiaoNetContext.Connection.cs`、`MiaoNetContext.cs` 核对并补齐当前代次新凭据的接收与持久化，防止旧连接回写。验证握手成功后首包中断。
- [√] 3.5 扩展 `CeleMiaoAuthenticatorTests.cs` 和连接生命周期测试，覆盖两轮刷新、旧提供端未轮换、重连、重启、400、5xx 和非 JSON 响应。确认日志无敏感内容。

## 4. MiaoNet 0.6 与游戏内渐变

- [√] 4.1 在 `MiaoNet.Shared/Data/PlayerInfo.cs` 与渐变值类型中实现模式、色数和有序色值的二进制读写。在 `Connection/Connection.cs` 更新版本。对应 [版本升级](why.md#版本升级)。
- [√] 4.2 同步 `MiaoNet.Client/ModFolder/everest.yaml` 和 `ConnectionVersionTest.cs`。覆盖两端同为 0.6、双向混用 0.5 拒绝及补丁版本兼容。
- [√] 4.3 在认证器与共享解析器中解析 `color`，保持纯色与默认值。核对本地认证、模拟玩家和 Minecraft 桥接的构造调用。
- [√] 4.4 在 `RefBinarySerializationTest.cs`、`PacketFramingTests.cs` 和颜色测试中验证两个方向、三种数量、初始包中多个玩家、加入包、截断、越界和非法模式。
- [√] 4.5 在 `MiaoNetFont.cs`、独立名称渲染器和纹理缓存中实现整段文字渐变、单字纵向插值与纯色回退，验证缓存淘汰。对应 [游戏显示](why.md#游戏显示)。
- [√] 4.6 在 `GhostNameTag.cs`、`PlayerListComponent.cs` 和 `OnlinePlayer.cs` 分离头像和文字，保持布局、描边、缩放、透明度与屏幕边缘行为。
- [√] 4.7 在 `ChatTextSegment.cs`、`ChatMessageFactory.cs` 和 `MiaoNetFont.cs` 传递并绘制发送者样式。检查聊天分行、折叠和私聊，不污染正文。
- [√] 4.8 在模组绘制与卸载入口管理缓存资源，验证字体切换、设备重建和重连。对比多人列表的帧耗时与缓存增长。

## 5. 论坛头衔选择

- [√] 5.1 在 `flaurm-celeste-net/src` 的颜色解析类、`TitleSettingsController.php` 和 `ApiUserController.php` 中统一读取、去重、候选校验、保存及输出。对应 [论坛选择](why.md#论坛选择)。
- [√] 5.2 更新 `js/src/forum/TitleSettings.jsx` 和 `less/forum.less`。显示色带、方向、头衔与昵称预览，仅可选择头衔，徽章配色为只读预览。
- [√] 5.3 更新 `locale/zh-Hans.yml`、`locale/en.yml`。按现有锁文件构建前端，核对 `js/dist/forum.js`。
- [√] 5.4 使用隔离测试验证 GET、PATCH、保存后重新加载和游戏读取。覆盖用户组、已获隐藏徽章、默认值、历史错配、未获渐变、拒绝手工提交颜色和非会话写入。

## 6. 联调、安全检查与交付

- [√] 6.1 用同一组两色、三色和四色样本逐一验证两个方向，从管理员编辑、玩家选择、保存重载到客户端名牌、列表和聊天。记录纯色、空头衔、中文单字和头像开关的结果。
- [√] 6.2 运行 MSTest，构建客户端、服务端、模拟客户端和 PacketDumpInspector。验证 PHP 语法、插件测试、前端生产构建及实际加载的产物。区分自动化与游戏内实测结果。
- [√] 6.3 检查下载限制、CSS 白名单、论坛会话和权限、令牌脱敏、依赖漏洞及许可证。核查备份和回退路径，首轮测试限于隔离环境。
- [√] 6.4 按实施结果同步知识库模块、API、数据、架构决策和变更日志。回填任务状态并将整个方案包迁移至 `history/YYYY-MM/`，更新索引并扫描遗留方案。
- [√] 6.5 只提交已审核变更，核对 MiaoNet 及个人 Fork 的远端分支和提交。列出两个本地插件的交付位置、版本升级顺序、需重新授权的情形和未验证事项。

## 7. 用户补充的徽章绑定规则

- [√] 7.1 仅允许对应的已获徽章背景提供渐变。设置页移除颜色编辑，服务端拒绝客户端上报配色。用户组只保留纯色。
- [√] 7.2 在游戏端移除本地设色入口，禁止自定义认证注入渐变。复测管理员改色、徽章撤销、同名优先级、本人无权使用的徽章和新旧数据错配。
- [√] 7.3 重建并验证包内产物，替换旧交付包，更新记录并推送。

## 8. 实机渐变修复与正式交付

- [√] 8.1 修正名称纹理的准备时机，支持已绑定离屏渲染目标的场景，合成后恢复原绑定。通过蔚蓝、论坛 OAuth 和本机 Debug 服务器实测玩家列表。
- [√] 8.2 从 Release 客户端和服务端替换包解压后复测 D3D11 渲染及协议互通。独立提供客户端和不含站点配置、证书的服务端文件。

## 交付边界

联调使用本机真实程序集、离线 FNA 设备、隔离的 SQLite 论坛和加载生产资源的浏览器测试页。随后按用户授权通过论坛 OAuth 连接本机服务，验证游戏内玩家列表。未部署游戏生产服，未访问论坛生产数据库。两处论坛扩展因原目录没有 Git 远端，在本机交付源码与安装包。
