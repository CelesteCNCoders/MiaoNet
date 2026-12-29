# Everest 客户端

`source/MiaoNet.Client` 负责服务器连接、Ghost 同步和游戏界面。

## 规范

### 头像加载

`MiaoNetContext.SafePrepareAvatarAsync` 根据连接代次排队，在游戏线程调用 `VirtualContent.CreateTexture`，以 64 × 64 的表情注册。没有地址时使用默认头像，纹理解码失败使用缺失头像。

### 玩家名称

`PlayerName` 持有头像标记和独立的名称文本。`MiaoNetFont.DrawName` 统一渲染名牌、玩家列表和聊天发送者，头像保留原色。`GhostNameTag` 处理透明度、缩放与屏幕边缘限制。`PlayerListComponent` 按字体测量结果定位文本。

玩家无法手动指定渐变，配色来自论坛已获得的徽章。本地认证菜单也不提供手动配色。

### 渐变缓存

`GradientMask` 按实际字形偏移、字距和纹理范围组合颜色。整段头衔及昵称共用 2 至 4 个等距 sRGB 色标，单个汉字也能纵向渐变。描边复用同一纹理，透明度随当前界面变化。

在 `RenderCore` 入口每帧最多合成四个名称。缓存键为字体、名称和渐变，按最近使用顺序回收。上限为 256 项、约 24 MiB 的 RGBA 像素。资源尚未准备好、文字过长或设备异常时使用首色。切换语言、设备重置、断开连接与卸载都会清理资源。

## 头像缓存与格式

旧版将原始 WebP 响应直接命名为 PNG。`AvatarCache` 在判断新鲜度前验证旧条目，自动转换旧文件，损坏时重新请求。服务器返回 304 时保留已有校验器。相同地址共享一次加载，同时最多处理四个地址，替换失败则保留上次有效图片。

`AvatarImage` 使用 RecursiveAI.OneImage 1.16.0 识别 WebP、PNG、JPEG 与 GIF，取首帧并保持透明度，按比例缩小至最长边 512 像素，输出 PNG。输入最多 5 MiB、每边 4096 像素。发行时一并包含 OneImage.dll 和许可文本。
