# MiaoNet 项目概述

MiaoNet 是基于 Everest 的 Celeste 联机模组。玩家在论坛完成授权，服务器向同一会话中的客户端同步玩家资料、频道和游戏状态。开发构建也支持本地登录。0.6 将首色和可选的横向或纵向渐变一起同步给同版本玩家。

## 模块索引

| 模块 | 当前职责 |
| --- | --- |
| [客户端](modules/client.md) | 连接、头像、玩家列表和头顶名牌 |
| [连接层](modules/client-shared.md) | 客户端与模拟客户端共用的连接流程 |
| [聊天组件](modules/chat.md) | 输入、补全、聊天文本和消息显示 |
| [共享协议](modules/protocol.md) | 握手、数据包和玩家信息 |
| [服务端](modules/server.md) | 认证、玩家生命周期、管理服务与桥接 |
| [论坛集成](modules/forum.md) | OAuth 令牌、玩家资料和头衔设置 |
| [模拟客户端](modules/mock-client.md) | 模拟连接 |
| [包检查工具](modules/inspector.md) | 离线解读转储 |
| [自动化测试](modules/tests.md) | 认证、协议、连接与聊天回归 |

## 快速链接

[技术约定](../project.md) · [架构](arch.md) · [接口](api.md) · [数据](data.md) · [变更日志](../CHANGELOG.md) · [历史索引](../history/index.md)
