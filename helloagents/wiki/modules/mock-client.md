# 模拟客户端

`source/MiaoNet.MockClient` 是不依赖游戏进程的 .NET 8 连接工具。

## 规范

### 多连接验证

`Program` 接受实例数并创建 `MockInstance`，回车后关闭。测试限定到隔离的开发服务，使用模拟身份。版本、握手和玩家资料必须与待测服务端一致。

## 依赖

链接 `MiaoNet.Shared` 和 `MiaoNet.ClientShared`。0.6 使用更新后的资料布局，未传渐变的模拟身份仍显示纯色。模拟连接不验证纹理、中文字体或游戏内布局。
