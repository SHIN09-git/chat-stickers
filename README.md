# Chat Stickers · 表情库

用自己的表情包和 Codex 聊天。支持从 QQ 或文件夹批量导入，默认只保存在本机，不消耗识别 Token。想和 Codex 斗图时，可以开启「让 Codex 主动发表情包」。

## 在 Codex 里安装

Windows 和 Mac 共用同一个 [GitHub 插件市场](https://github.com/SHIN09-git/chat-stickers/blob/main/.agents/plugins/marketplace.json)。需要能运行 `codex plugin` 的 Codex、Git 和本机执行权限。Windows x64 还需要 Python 3.9 或以上版本。Mac 版处于测试阶段。

可以把下面这句话发给本机 Codex，检查来源后再同意安装。

> 请添加 GitHub 插件市场 SHIN09-git/chat-stickers，并安装 chat-stickers@shin09-stickers。

也可以在终端执行以下两条命令。已有独立版的用户请先看[切换说明](INSTALL.md#codex-插件版)。

```sh
codex plugin marketplace add SHIN09-git/chat-stickers
codex plugin add chat-stickers@shin09-stickers
```

新开一个对话说「打开表情库」。第一次打开时，插件会从 GitHub Releases 下载对应系统的桌面程序并核对 SHA-256。Windows 在托盘显示笑脸，Mac 在菜单栏显示笑脸。桌面程序负责选图、预览和导入。若 Codex 暂时还没列出插件，重启客户端。

**更新**　退出表情库后，对 Codex 说「刷新 shin09-stickers 市场，重新安装 chat-stickers@shin09-stickers」。也可以按[更新步骤](INSTALL.md#codex-插件版)操作。再次打开时会按新版插件指定的版本下载程序。更新不会替换图库。

## 独立安装包

| 下载安装包 | 版本 | 适用系统 | 安装与使用 |
| --- | --- | --- | --- |
| **[下载 Windows 版（ZIP）](https://github.com/SHIN09-git/chat-stickers/releases/download/v1.2.0/ChatStickers-v1.2.0-win-x64.zip)** | 稳定版 v1.2.0 | Windows x64 | [Windows 指南](INSTALL.md) |
| **[下载 Mac 版（ZIP）](https://github.com/SHIN09-git/chat-stickers/releases/download/v1.2.0/ChatStickers-v1.2.0-macOS-universal.zip)** | **测试版** v1.2.0 | macOS 13 及以上，Apple 芯片和 Intel 通用 | [Mac 指南](https://github.com/SHIN09-git/chat-stickers/blob/main/Mac/README.md) |

Mac 测试版尚未经过 Apple 公证，QQ 收藏导入为实验功能。查看[更新记录与测试结果](https://github.com/SHIN09-git/chat-stickers/blob/main/CHANGELOG.md)，或到[发布页](https://github.com/SHIN09-git/chat-stickers/releases)下载旧版和校验文件。

[快速安装](#快速安装) · [开始使用](#开始使用) · [导入表情](#导入表情) · [数据与隐私](#数据与隐私) · [MIT 许可证](LICENSE)

## 快速安装

已装好 Codex 插件的用户可以直接跳到[开始使用](#开始使用)。下面的步骤用于单独安装桌面程序。

**Mac**　解压后，将 `Chat Stickers.app` 拖到「应用程序」再打开。点击菜单栏的笑脸导入表情，点一下表情复制，再回到 Codex 按 `⌘V` 粘贴。首次打开遇到系统提示时，请查看 [Mac 指南](https://github.com/SHIN09-git/chat-stickers/blob/main/Mac/README.md)。

**Windows**　准备好 Codex 桌面端、PowerShell 7 和 Python 3。安装包已包含 [.NET 10 LTS](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) 桌面运行时。只有从源码构建时才需要 .NET 10 SDK。

1. 下载上方的 Windows 安装包。升级前，请先从托盘菜单退出旧版。
2. 完整解压，在能看到 `install.ps1` 的目录打开 PowerShell 7。
3. 确认脚本来源后运行下面的命令。

```powershell
./install.ps1
```

安装后，双击桌面上的「表情库」或点击系统托盘图标。笑脸按钮会跟随 Codex 窗口，也可以拖到合适的位置。使用 Git、排查安装失败和卸载的方法见 [Windows 指南](INSTALL.md)。

## 开始使用

首次安装时图库为空。下文以 Windows 版为例，Mac 版的操作、权限和数据存放位置见 [Mac 指南](https://github.com/SHIN09-git/chat-stickers/blob/main/Mac/README.md)。

1. 点击输入框旁的笑脸，打开「导入」菜单，选择「从 QQ 导入」或「选择文件夹」。也可以直接把图片拖入面板。
2. 在「全部」中按文件名或已识别的标签搜索。搜索「动图」可筛选动画，鼠标停在缩略图上即可预览。
3. 左键点击表情尝试粘贴到草稿，确认后由你发送。右键点击只复制。若焦点没有回到输入框，在输入框内按 `Ctrl + V`。动图也可以直接拖入输入框。

## 让 Codex 主动发表情包

**默认关闭。** 从 v1.0.0 升级后也需要重新确认。原有图片、标签和排序保留，旧识别队列不会自行启动。

勾选面板顶部的「让 Codex 主动发表情包」，先看待识别数量和额度提示，再点「确认开启」。插件会将还没有标签的表情和新导入表情的缩略图发给 Codex，用来识别含义、情绪和适用场景。**识别会消耗 Codex 额度（Token）**。已有标签直接复用。

- 识别完成后，试着说「来斗图，挑张表情回我」。Codex 可以在合适的闲聊场景里选图回复。若新安装的 Skill 没有生效，重启 Codex 后再试。
- 在 QQ、文件夹或剪贴板导入预览中，取消勾选「为这批表情打标签」就能跳过本批识别。未打标签的个人表情仍可手动发送。点「… → 补打标签」或重新开启主动回图时，会处理所有缺少标签的表情。
- 取消勾选「让 Codex 主动发表情包」可停止后续识别和主动选图。插件会尝试取消正在处理的任务，已发出的请求可能已经消耗额度。原有标签保留，仍可本地搜索。

## 导入表情

| 导入入口 | 适用情况 |
| --- | --- |
| 选择图片 | 直接导入一张或多张本地图片，也可以把文件拖进主面板。 |
| 选择文件夹 | 从目录批量预览，框选或全选后导入。 |
| 从 QQ 导入 | 先登录桌面 QQ，选择检测到的账号，再勾选收藏表情。 |
| 从剪贴板导入 | 粘贴图片或文件。剪贴板只提供一帧时，导入结果是静图。 |

支持 PNG、JPEG、GIF 和 WebP，单个文件最大 20 MiB。相同内容会跳过。想保留动图，请优先导入原文件。接收端是否播放动画取决于客户端。

QQ 导入按本机文件创建时间倒序排列。绿色圆点表示当前 Windows 会话中的 QQ 进程正在使用该账号的数据文件，无法据此确定服务器在线状态。插件查询文件占用情况，不读取聊天记录、账号密码或数据库内容。切换账号会清空上一账号的预览和选择，确认导入和写入图库时会再次检查账号。

## 排序和管理

- **排序**　「全部」默认最新添加在前。「排序 → 拖动调整顺序」支持拖动插入，点「完成」保存，点「取消」放弃。「最近」按使用时间排列。
- **多选**　在导入预览或「… → 管理表情」中拖动框选，按住 `Ctrl` 框选可反选。管理时「全选」只选中当前列表，切换分类或修改搜索词会清空选择。
- **删除**　核对数量后点「确认删除」。个人表情只移除图库中的副本和关联记录，原文件保留。程序会请求 Windows 将副本移入回收站。
- **按钮**　在「…」菜单里可以关闭自动粘贴、隐藏笑脸或恢复按钮默认位置。

## 自定义图库文件夹

点「••• → 自定义图库文件夹…」，选择存放位置，再确认复制。首次切换时创建 `ChatStickers-Windows` 或 `ChatStickers-Mac` 子文件夹，复制表情、标签、顺序和设置，保留原件。所选目录里原有的其他图片不会自动导入。

选择已有图库或点「恢复默认图库」时，只切换到那里已有的内容和设置。两边不会自动同步或合并。移动硬盘要先连接再打开。Windows 和 Mac 各用各的图库格式。

## 数据与隐私

| 操作 | 会使用哪些数据 |
| --- | --- |
| 本地导入、搜索和管理 | 图库副本、标签、缩略图、排序和最近记录默认保存在 `%LOCALAPPDATA%\ChatStickers`。Windows 可能重定向此目录。点击「… → 打开图库文件夹」可查看实际存放的个人收藏。 |
| 开启后识别或补打标签 | 插件用已登录的 Codex 处理编号缩略图，动图最多抽取 6 帧。缩略图可能含有头像、文字等个人信息，请确认愿意交给 Codex 处理后再开启。 |
| 让 Codex 选图回复 | 本地脚本按关键词、标签和[同义词表](skill/chat-stickers/assets/synonyms.txt)匹配。候选描述和选中图片的本地路径可能进入对话。开关关闭时，脚本不读取图库或返回候选。 |
| 复制或自动粘贴 | 静图放入 Windows 剪贴板，动图以文件形式复制。程序借助 Windows 辅助功能定位输入框，无法确认目标时保留剪贴板内容供手动粘贴。 |

手动发到对话里的图片会作为消息内容交给 Codex 处理，正常聊天仍会使用额度。

分享问题截图或日志前，请遮住账号、个人路径、收藏内容和聊天信息。不要把个人数据目录或整个开发工作区上传到仓库。

## 开发检查

从仓库根目录运行下面的命令，只构建程序并测试本地选图，不安装托盘程序。如果按安装说明解压了用户版 SDK，请把命令中的 `dotnet` 换成 `& "$env:LOCALAPPDATA\Microsoft\dotnet-10-x64\dotnet.exe"`。

```powershell
dotnet build ./Panel/ChatStickers.csproj -c Release
python -B ./tests/test_pick.py
```

桌面回归测试可使用 `python tests/make_fixtures.py tests/fixtures` 在新目录生成临时几何图形。这一步单独需要 Pillow。测试素材不会加入安装包。生成 Windows 安装包可运行 `./tools/Build-Release.ps1`，输出位于 `dist`。

## 许可证

本项目采用 [MIT 许可证](LICENSE)。分发时请保留版权声明和许可文本。SkiaSharp 及其原生依赖沿用各自的许可，相关声明随程序安装。用户自行导入的图片不属于项目发行内容。
