# Everest 客户端

`source/MiaoNet.Client` 负责服务器连接、Ghost 同步和游戏界面。

## 规范

### 头像加载

`MiaoNetContext.SafePrepareAvatarAsync` 根据连接代次排队，在游戏线程调用 `VirtualContent.CreateTexture`，以 64 × 64 的表情注册。没有地址时使用默认头像，纹理解码失败使用缺失头像。

### 玩家名称

`OnlinePlayer.GetDisplayName` 可拼接头像、头衔与昵称。`GhostNameTag` 处理透明度、缩放与屏幕边缘限制。`PlayerListComponent` 按字体测量结果定位文本。

## 头像缓存与格式

旧版将原始 WebP 响应直接命名为 PNG。`AvatarCache` 在判断新鲜度前验证旧条目，自动转换旧文件，损坏时重新请求。服务器返回 304 时保留已有校验器。相同地址共享一次加载，同时最多处理四个地址，替换失败则保留上次有效图片。

`AvatarImage` 使用 RecursiveAI.OneImage 1.16.0 识别 WebP、PNG、JPEG 与 GIF，取首帧并保持透明度，按比例缩小至最长边 512 像素，输出 PNG。输入最多 5 MiB、每边 4096 像素。发行时一并包含 OneImage.dll 和许可文本。
