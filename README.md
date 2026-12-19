# MiaoNet

CelesteNet 的一个重写, 以期望应对数以百计的蔚蓝联机玩家.  
称为 MiaoNet, 在可能与之前基于 CelesteNet 的 Miao.CelesteNet(也可能被称为 MiaoNet) 混淆时可以使用 MiaoNet+ 进行区分.  
目前该项目仍在早期的开发中(如你所见目前分支名也叫 `wip`). 尽管已经有了部分对外接口, 但仍然不太推荐过早去依赖它, 因为它仍然不稳定, 随时可能会进行破坏性更改.  

## 表情编辑器

在 MiaoNet 设置中打开「编辑表情」。编辑内容仅用于预览，退出时不会保存。

默认使用键盘或手柄导航。开启「表情编辑器使用鼠标」后，使用鼠标点击、滚动和右键返回，键盘仅用于输入文字。编辑器内不会自动切换导航方式。

- `Tab` / `Shift+Tab`：正向或反向切换表情栏与编辑栏，选取资源时切换网格与详情。按 `P` 播放当前表情。
- 使用游戏菜单方向键、确认键和取消键导航。表情栏上下选择并预览，左右选择同行操作，确认进入编辑。编辑栏左右调整选项或选择帧操作，取消返回表情栏。
- `Home` / `End` 跳到首尾，`PageUp` / `PageDown` 或 Everest 菜单翻页键翻页。表情栏首尾相连，新增按钮在第一行。
- 资源网格中确认进入文件夹或资源详情，在详情中确认加入整组或单帧。取消逐层返回。
- 在编辑栏选择「拆散」，可将动画组原地展开为按播放顺序排列的单帧，分别移动或删除。拆散后最多可有 255 项。
- 确认文字表情或用 `Tab` 切入编辑栏后即可输入文字，按 `Enter` 或 `Esc` 返回表情栏。

## 项目

有关项目结构和环境配置的内容可以参考 [docs/project.md](./docs/project.md).

## LICENSE

本项目部分借鉴了 [CelesteNet](https://github.com/0x0ade/CelesteNet)([MIT](https://github.com/0x0ade/CelesteNet/blob/e962823cf9666024fd255db9cb5d72a3a5c4d7c6/LICENSE))
的一些实现, 约定, 以及使用了一些[图片资源](./source/MiaoNet.Client/ModFolder/Graphics/Atlases/Gui/miaonet).

## Credits

- sky scale: 绘制了直播模式以及合影模式的图标(`live_mode.png`, `group_photo_mode.png`)