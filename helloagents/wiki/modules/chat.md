# 聊天组件与显示

`source/ChatInputBox/ChatInputBox` 提供输入、补全、标签页、历史和消息显示。游戏适配层位于 `MiaoNet.Client`。

## 规范

### 聊天分段

`ChatTextSegment` 记录文字、样式、首色及可选的 `IChatTextDecoration`。游戏只给有渐变的发送者段附加 `PlayerName`，正文解析器无法创建这个标记。`ChatMessageFactory` 在公开、频道和地图聊天中分别构造发送者段与正文段，私聊使用本地化消息格式。

### 渲染与折叠

`ScalelessChatTextRenderer` 把文本交给 `MiaoNetFont`。公开消息折叠后省略发送者，私聊按发送者折叠。头像和文字的合并宽度用于布局。正文解析、提及匹配、私聊提示和折叠键不依赖配色。

## 依赖

独立组件带有示例项目。测试通过源码链接运行，避免引入 Celeste 进程。
