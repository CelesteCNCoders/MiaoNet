# 变更日志

按 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.0.0/) 组织，版本以共享协议和客户端清单为准。

## 未发布

## 0.6.0-alpha · 2026-12-29

### 新增

- 论坛头衔和玩家名称支持 2 至 4 个颜色，方向为从左到右或从上到下。游戏的名牌、玩家列表和公开、地图、频道聊天共享名称配色。
- FoF Badges 个人分支提供颜色编辑、排序与预览。玩家只能选择头衔，渐变由本人已获徽章的当前背景决定。移除手动设色并拒绝自定义登录附带的渐变。

### 修复

- [头像修复](https://github.com/CelesteCNCoders/MiaoNet/commit/684099f264ab42d3b0c58c221b8a70287aecd470) 按内容解码 WebP、PNG、JPEG 和 GIF，自动修复旧缓存，保留透明度。
- OAuth 刷新时签发并保存替代令牌，握手成功即排队写回凭据。读取论坛资料使用单次请求的 Bearer 头，错误日志过滤敏感值。

### 升级

- 共享协议为 0.6.0。0.5 的用户和服务端须同步升级。论坛设置保存后重新连接生效。
- 部署时配套升级两个论坛扩展和 [FoF Badges 个人分支](https://github.com/Small-Miao/badges/tree/2.x)。已失效的旧凭据需要重新授权。详见[实施记录](history/2026-12/202612292011_avatar_oauth_badge_gradients/how.md)。
