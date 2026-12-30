# 更新记录

[安装与更新](INSTALL.md#codex-插件版) · [下载各版本](https://github.com/SHIN09-git/chat-stickers/releases)

## [v1.2.0](https://github.com/SHIN09-git/chat-stickers/releases/tag/v1.2.0) · Codex 插件和自定义图库

Windows x64 稳定版和 macOS 13 及以上测试版共用 GitHub 插件市场。安装 `chat-stickers@shin09-stickers` 后，在新对话中说「打开表情库」。首次启动会下载对应系统的桌面程序并校验安装包。更新前先退出表情库，再刷新市场并安装新版本。

- **换个位置存表情**　点「••• → 自定义图库文件夹…」，选择存放位置。第一次切换会复制表情、标签、排序和设置，并保留原件。目录里其他图片不会自动导入。
- **切回旧图库**　选择以前的存放位置，或点「恢复默认图库」。两个图库各自保存，切换时不合并。移动硬盘断开时，选图程序会停止返回表情。
- **保留发图选择权**　新安装的图库为空。默认只在本机导入、搜索和选图。手动发图会占用剪贴板，最后由你确认发送。只有主动开启回图后，Codex 才会收到待识别表情的缩略图，识别会消耗额度。

### 验证范围

| 项目 | 结果 |
| --- | --- |
| [插件安装和市场刷新](https://github.com/SHIN09-git/chat-stickers/actions/runs/52714469548) | Windows、Intel Mac、Apple 芯片 Mac 通过。 |
| [Mac 通用安装包](https://github.com/SHIN09-git/chat-stickers/actions/runs/52714469561) | 在 Intel 和 Apple 芯片上验证解压后的应用、动图导入、图库切换和默认关闭回图。 |
| [已发布的 Mac ZIP](https://github.com/SHIN09-git/chat-stickers/actions/runs/52714469548/job/163144511082) | 在 macOS 15 的 Apple 芯片环境核对校验值，验证面板加载、缩略图和选图开关。 |

Mac 版尚未经过 Apple 公证。Mac 的 QQ 导入仍属实验功能。账号检测使用模拟目录做回归测试，实际可用性取决于 QQ 版本和文件访问权限。详见 [Mac 使用说明](Mac/README.md)。

## [v1.2.0-beta.1](https://github.com/SHIN09-git/chat-stickers/releases/tag/v1.2.0-beta.1) · 首个 Mac 测试版

提供适用于 Intel 和 Apple 芯片的通用安装包。可从菜单栏打开图库，点选表情后按 ⌘V 粘贴。

## [v1.1.1](https://github.com/SHIN09-git/chat-stickers/releases/tag/v1.1.1) · Windows 图库路径修复

修复 Windows 重定向应用数据目录时，「打开图库文件夹」找不到实际位置的问题。

## [v1.1.0](https://github.com/SHIN09-git/chat-stickers/releases/tag/v1.1.0) · 主动回图改为按需开启

默认关闭识别和主动回图。从 v1.0.0 升级后需要重新确认。关闭开关后保留已有标签。

## [v1.0.0](https://github.com/SHIN09-git/chat-stickers/releases/tag/v1.0.0) · 首个 Windows 版本

支持批量导入、动图预览、搜索、排序和框选管理。
