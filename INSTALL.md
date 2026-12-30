# 安装 Chat Stickers

[返回使用说明](README.md) · [环境要求](#环境要求) · [安装](#安装) · [验证](#验证) · [常见问题](#常见问题) · [更新与卸载](#更新与卸载)

## Codex 插件版

适用于能运行 `codex plugin` 的 Windows x64 和 macOS 13+（测试版）。需要 Git、GitHub 访问和本机执行权限。Windows 另需 Python 3.9+，Mac 使用系统工具。若组织限制第三方市场，请先咨询管理员。

- 旧版用户先退出托盘或菜单栏中的表情库。若以前安装过独立版选图技能，确认是本项目后，将 `$CODEX_HOME/skills/chat-stickers` 整个备份到 skills 目录外，避免两个入口同时选图。未自定义时，`CODEX_HOME` 通常为用户目录下的 `.codex`。个人图库无需移动。旧桌面快捷方式仍然指向旧版。
- 按 [README](README.md#在-codex-里安装) 添加市场并安装。插件采用独立的桌面程序，安装插件本身不启动程序、不读取图库。新对话里说「打开表情库」后才会下载并校验。Windows 程序保存在 `$CODEX_HOME/chat-stickers/v1.2.0`，Mac 程序保存在 `~/Library/Application Support/ChatStickers-runtime/v1.2.0`。Mac 程序未经 Apple 公证，首次打开请看 [Mac 指南](https://github.com/SHIN09-git/chat-stickers/blob/main/Mac/README.md)。
- 更新时先退出桌面程序，让 Codex 运行下面两条命令，再新开对话说「打开表情库」。第一条刷新市场，第二条安装市场里的版本。请在配置了同一个 CODEX_HOME 的环境中执行。

```sh
codex plugin marketplace upgrade shin09-stickers
codex plugin add chat-stickers@shin09-stickers
```

- 如果自动下载失败，可以从本项目 Release 下载对应的 ZIP，再让本机 Codex 在插件内执行启动脚本的 `--install-zip <完整路径>`，它会对照插件内置的校验值再安装。校验失败请停止，勿跳过校验。
- 卸载时先退出桌面程序，在 Codex 中卸载插件，或执行 `codex plugin remove chat-stickers@shin09-stickers`。如不再需要该市场，再执行 `codex plugin marketplace remove shin09-stickers`。程序缓存和图库独立。可以另行移除上面列出的版本目录，保留默认图库、自定义图库和旧安装备份。

### 更换存放位置

点「••• → 自定义图库文件夹…」并选择父目录。首次切换先复制，成功后才改用新位置。保留原库，后续新增内容互不影响。选择以前创建的图库可以重新接入。「恢复默认图库」会恢复默认位置原有的内容和设置，不会合并。换库前请先完成导入和识别，不要将图库放在插件缓存或程序目录里。

以下步骤仅用于 Windows 独立版，无需在插件版上重复安装。

## 环境要求

推荐下载 Windows x64 安装包，使用普通用户权限安装。Windows 安装包自带运行时，无需 Git、.NET SDK 或 NuGet。选择源码安装时，首次构建需要访问 NuGet。

| 组件 | 用途和检查方法 |
| --- | --- |
| Windows x64 与 Codex 桌面端 | 打开 Codex。开启「让 Codex 主动发表情包」后，识别表情还需要本机 Codex 命令行组件和已登录的 ChatGPT 账号。 |
| [PowerShell 7](https://learn.microsoft.com/zh-cn/powershell/scripting/install/install-powershell-on-windows) | 在终端中运行 `$PSVersionTable.PSVersion`，查看主版本号。 |
| 仅源码安装需要 [.NET 10 SDK（Windows x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0) | 运行 `dotnet --list-sdks` 确认有 10.0.x SDK，运行 `dotnet --list-runtimes` 确认有 `Microsoft.WindowsDesktop.App 10.0.x`。单独的运行时不能编译源码。 |
| [Python 3](https://www.python.org/downloads/windows/) | 运行 `python --version`。安装测试和选图脚本使用 Python 标准库，已用 Python 3.12 验证。 |

> **运行框架的支持状态**
> 项目面向 `net10.0-windows`。根据[微软支持周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)，.NET 10 是长期支持版本（LTS），支持至 2028 年 11 月 14 日。建议安装最新的 10.0.x 补丁。

## 安装

### Windows 安装包

1. 打开 [最新 Release](https://github.com/SHIN09-git/chat-stickers/releases/latest)，下载 `ChatStickers-v1.2.0-win-x64.zip`。可用 `Get-FileHash .\ChatStickers-v1.2.0-win-x64.zip` 核对同一页面的 `SHA256SUMS.txt`。
2. 将 ZIP 完整解压到新目录。在能看到 `install.ps1`、`bin` 和 `skill` 的目录打开 PowerShell 7。
3. 确认来源并检查脚本后运行 `./install.ps1`。首次安装没有预设表情，启动后请按[验证](#验证)中的步骤导入。

### 从源码安装

从源码安装时通常使用系统安装的 .NET 10 SDK。如果没有管理员权限，也可以从上表的微软下载页选择 Windows x64 的 SDK ZIP，将内容解压到 `%LOCALAPPDATA%\Microsoft\dotnet-10-x64`，确保该目录直接包含 `dotnet.exe`。当系统没有可用的新版 SDK 和 .NET 10 桌面运行时，或终端选中了这个目录时，脚本会使用这里的 SDK，生成自带运行时的程序。这样从桌面也能启动，无需更改系统环境变量。使用这种方式时，请在更新 SDK 后重新运行安装脚本，让程序用上运行时补丁。

#### 使用源码 ZIP

1. 从仓库的「Code → Download ZIP」下载源码，或使用项目提供的源码包。
2. 完整解压，进入同时包含 `install.ps1`、`Panel` 和 `skill` 的目录。在这个目录打开 PowerShell 7。
3. 确认源码可信并查看 `install.ps1` 后运行以下命令。

```powershell
./install.ps1
```

#### 使用 Git

如果已安装 Git，可以在准备存放源码的目录里运行以下命令。

```powershell
git clone https://github.com/SHIN09-git/chat-stickers.git
Set-Location -LiteralPath ./chat-stickers
./install.ps1
```

### 脚本会做什么

脚本使用预编译的 Windows 托盘程序，源码安装时会先在本机编译。随后脚本运行本地选图测试，把程序和 Skill 复制到同一安装目录，再创建桌面快捷方式并启动托盘。安装过程不会自动导入 QQ 表情。

| 内容 | 位置 |
| --- | --- |
| 程序和 Skill | 默认在 `%USERPROFILE%\.codex\skills\chat-stickers`。设置了 `CODEX_HOME` 时，改用该目录下的 `skills\chat-stickers`。 |
| 桌面快捷方式 | `表情库.lnk`。同名快捷方式如果指向其他程序，脚本会保留它。 |
| 个人数据 | `%LOCALAPPDATA%\ChatStickers`。包含个人图片、标签、预览、队列、排序和使用记录。 |

如果使用自定义 `CODEX_HOME`，请让安装终端和 Codex 使用同一配置。脚本优先读取当前进程的环境变量，其次读取当前用户的环境变量。

## 验证

1. 看到「表情库已启动」后，点击系统托盘中的表情库图标。如果没有看到图标，请展开托盘的隐藏图标区。
2. 默认只在本机导入。点「导入 → 从 QQ 导入」或「导入 → 选择文件夹」，添加自己的图片。按文件名搜索，检查导入结果。导入动图后可以悬停预览。
3. 切回 Codex，点击笑脸选一张刚导入的表情。检查草稿即可，不需要发出消息。
4. 想让 Codex 主动回图时，勾选「让 Codex 主动发表情包」。确认要将未标注表情和今后新导入表情的缩略图发给 Codex 并消耗 Token 后，点「确认开启」。等表情有了标签，再说「用表情库挑张图给我加油」。若没有识别到 Skill，重启 Codex 后再开一个对话。

首次导入个人收藏前，请阅读[数据与隐私](README.md#数据与隐私)。

## 常见问题

| 现象 | 处理方法 |
| --- | --- |
| 找不到 `install.ps1` | 确认已经解压，在终端运行 `Test-Path -LiteralPath ./install.ps1`。结果应为 `True`。 |
| 系统阻止运行下载的脚本 | 先核对来源并阅读脚本。如果只是下载标记导致拦截，可在文件属性中单独解除对该文件的锁定。组织策略禁止脚本时，请联系管理员。 |
| 提示找不到 `dotnet` 或 `python` | 重新打开 PowerShell 7，按上表逐项检查。脚本调用的是 `python`，只配置 `py` 命令时需要修正 PATH。 |
| NuGet 还原失败 | 在源码根目录单独运行 `dotnet restore ./Panel/ChatStickers.csproj`，检查网络、代理和配置的 NuGet 源。 |
| 已有同名目录 | 先核实目录归属并备份内容。安装脚本不会覆盖无法识别的同名目录。 |
| 托盘能打开，输入框旁没有笑脸 | 把 Codex 切到前台，检查「… → 在 Codex 显示表情按钮」，再试「恢复按钮位置」。仍然看不到时可从托盘选图。 |
| 点击后只复制了表情 | 检查「… → 自动粘贴到 Codex」。若无法定位输入框，在草稿里按 `Ctrl + V`。 |
| QQ 账号列表为空 | 先登录 Windows 桌面 QQ，等几秒或点刷新。自定义数据目录可点「选目录」，选择对应的 `Tencent Files` 文件夹。 |
| 无法打标签 | 确认使用 ChatGPT 账号登录。程序当前查找 `%LOCALAPPDATA%\Programs\OpenAI\Codex\bin\codex.exe`。安装位置或命令行参数不兼容时，可关闭「让 Codex 主动发表情包」，继续手动选图。 |
| 打不开图库文件夹 | 请更新到 v1.2.0，再点「… → 打开图库文件夹」。从 Codex 启动时，Windows 可能会重定向图库路径。若提示同名文件占用，请先备份并移走冲突文件。 |

## 更新与卸载

**更新**　右键系统托盘中的「表情库」并选择「退出」。使用 ZIP 时，将新版解压到一个新目录。使用 Git 时，在原仓库目录运行 `git pull --ff-only`。从对应源码目录再次运行 `./install.ps1`。更新前建议备份个人数据目录。

从 v1.0.0 升级到 v1.2.0 后，主动回图和识别默认关闭。已有图片、标签和排序保留。若要继续使用，请按[验证](#验证)中的第 4 步开启。

**卸载**　先退出托盘程序，再移除桌面上指向此程序的快捷方式和上表中的 `skills\chat-stickers` 安装目录。重启 Codex 以刷新 Skill 列表。保留个人数据目录即可留存收藏和标签。只在确定不再需要这些数据时，另外删除 `%LOCALAPPDATA%\ChatStickers`。
