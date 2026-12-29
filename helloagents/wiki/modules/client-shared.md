# 客户端连接层

`source/MiaoNet.ClientShared` 以共享源码形式编入游戏客户端和模拟客户端。

## 规范

### 建立连接

`MiaoServerConnection` 依次负责建立连接、版本检查和握手。成功后进入数据包收发循环，调用方负责初始包和后续事件。

### 结束连接

`ConnectionLifecycleCoordinator` 管理连接代次，`BestEffortCleanup` 负责清理辅助逻辑。`Guard` 只运行当前代次的回调，保护头像注册和握手后的凭据写入。`NameTextureCache` 负责请求去重、像素预算和资源释放，测试使用可释放的替身。

## 依赖

握手类型、包注册表和编解码器见 [共享协议](protocol.md)。
