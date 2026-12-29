# MiaoNet 技术约定

本知识库记录 `CelesteCNCoders/MiaoNet` 的 `wip-alpha` 分支及论坛接口，当前模组版本为 0.6.0-alpha。参见[模块索引](wiki/overview.md)及[变更历史](history/index.md)。论坛插件源码独立维护。

## 构建

- `MiaoNet.slnx` 使用 C# 14。服务端及 MSTest 项目面向 .NET 10，客户端、模拟客户端和包检查工具面向 .NET 8。
- `source/Directory.Build.props` 定义认证开关。Release 默认启用 CeleMiao OAuth，Debug 支持本地认证。两端构建模式需一致，测试使用合成数据。
- 客户端需要安装 Everest 的 Celeste。构建时传入包含 `Celeste.dll` 和 `Celeste.Mod.mm.dll` 的 `CelesteRootPath`。模组清单记录 EverestCore 和 ChineseFontPack 的最低版本。
- `CelesteMod.targets` 会复制产物到模组目录。只做编译检查时传入 `-p:ModAssetsCopyType=none` 跳过游戏目录的链接与复制。
- Flarum 扩展使用 Composer 和各自的前端锁文件。核对 `extend.php` 实际加载的 `js/dist` 资源，禁止仅手改压缩包。安装个人 Fork 的 2.x 分支时固定并保留 Composer 锁文件。

## 修改与验证

使用 UTF-8 无 BOM，遵循 `source/.editorconfig`。共享代码以源文件链接到多个项目，协议改动同时验证游戏、服务器、模拟客户端及检查工具。运行 `dotnet test source/MiaoNet.UnitTest/MiaoNet.UnitTest.csproj` 并记录构建选项和未覆盖的场景。

日志按现有模块分类。禁止记录授权码、令牌、密钥、带令牌的地址或认证主体原文。文档与实际行为冲突时以当前实现核实并修订。
