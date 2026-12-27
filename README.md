![ResolutionMenu · 从桌面右键切换分辨率](docs/cover.svg)

<p align="center"><b>简体中文</b>　·　<a href="README.en.md">English</a></p>

<h1 align="center">分辨率菜单</h1>

<p align="center">把常用分辨率放进 Windows 桌面右键菜单。配置一次，重启后照常使用。</p>
<p align="center"><a href="https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe"><b>下载单文件 EXE</b></a>　·　<a href="https://github.com/INEEDBUG/ResolutionMenu/releases">版本记录</a>　·　<a href="LICENSE">MITNC-1.0</a></p>

## 我为什么做它

平常用电脑，我习惯 **1920 × 1080**。打《无畏契约》时，为了让画面全屏拉伸，我会先把整个 Windows 桌面切到 **1568 × 1080**，再打开游戏。

我已经在设备管理器里禁用了显示器，但每次开一局之前，还是得打开显示设置，在一长串分辨率里找到那一档。打完又要换回来。我想要的其实就跟压缩软件的右键菜单一样简单——桌面上一点右键，常用的两档就在手边。

于是有了 ResolutionMenu。你可以选自己的分辨率，关掉工具之后菜单仍然可用。

> 禁用显示器是我个人配置的背景。使用本工具无需禁用设备。画面能否铺满屏幕取决于显卡和显示器的缩放设置，工具只切换主屏显示模式。

## 第一次使用

1. 先切到日常分辨率，再打开 [ResolutionMenu.exe](https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe)。首次保存会记住此时的分辨率和刷新率。
2. 从主屏支持的分辨率中勾选常用项。若驱动提供 1920 × 1080 和 1568 × 1080，首次打开会预选这两档以及当前模式。可自由调整，最多 14 档。
3. 需要直接打开经典菜单时，勾选 **右键直接显示经典菜单**。点 **保存到右键菜单**。保存本身不会切换分辨率。
4. 在桌面空白处右键，选择 **切换分辨率**。如果 Windows 11 先显示精简菜单，点 **显示更多选项** 或按住 Shift 再右键。

<p align="center"><img src="docs/settings.png" width="794" alt="中文设置界面示例，左侧勾选两档分辨率，右侧预览菜单和经典菜单开关"></p>
<p align="center"><sub>示例界面使用模拟的分辨率和刷新率。实际列表由当前主屏和显卡驱动决定。</sub></p>

## 打完游戏，怎么恢复？

| 想做什么 | 从哪里操作 |
| --- | --- |
| 切回平时的画面 | 桌面右键 → 切换分辨率 → **恢复日常分辨率**。菜单继续保留。 |
| 更换快捷选项 | 打开 **管理分辨率…**，重新勾选后保存。日常模式不会被改写。 |
| 只恢复原先的右键样式 | 取消勾选 **右键直接显示经典菜单** 并保存。 |
| 移除整个工具 | 在管理页点 **恢复 Windows 原状**，确认还原首次保存的显示模式、撤销工具添加的经典菜单设置并移除菜单和应用副本。 |

切换后需要在 **15 秒内确认**，超时、关闭确认框或选择立即还原，都会尝试退回切换前的模式。若原显示模式已不可用，重置时可选择保留当前显示模式并仅移除工具。

## 使用前值得知道的几件事

- **主屏和刷新率**　程序通过 Windows 显示接口枚举和预检模式，优先保留当前刷新率，否则选择最接近的可用值。更改是临时的，不会写成系统开机分辨率。菜单和首次记录的日常模式会保留。
- **没有看到某一档**　先确认 Windows 在目标主屏上提供这档分辨率，再点 **重新检测**。程序不创建自定义时序，不修改显卡拉伸或游戏文件。
- **经典菜单是可选项**　默认关闭。启用后影响当前用户的桌面、文件和文件夹。Windows 更新可能改变这个选项的效果。
- **重启资源管理器**　更改右键样式或恢复原状时，程序会询问是否立即重启资源管理器。也可以稍后点窗口底部的 **重启资源管理器…**，或注销后重新登录。无需重启电脑。
- **先完成文件操作**　重启前请结束复制、移动、删除和解压。桌面和任务栏会短暂消失，文件夹窗口可能关闭。检测到文件操作或确认对话框时，程序会停止重启。
- **保留原有设置**　程序记住两个用户级注册表项的原始状态，已有的经典菜单设置会保留。遇到其他程序写入的冲突值会停止启用。恢复原状只撤销本工具的改动。
- **单文件分发**　只需下载一个 EXE。首次保存会将程序复制到 <code>%LOCALAPPDATA%\ResolutionMenu</code>，并注册当前用户的桌面菜单。下载的文件可以移走。无开机启动项、常驻服务或联网更新。自行卸载时会短暂调用系统 PowerShell，在程序退出后校验并清理自己的副本。下载的原件会保留。

> 若新桌面已启动但任务栏卡住，程序可能询问是否强制结束未退出的旧进程。默认选“否”。只有确认没有进行中的文件操作时才选“是”。程序会重新检查进程和窗口，仅在检查通过后结束旧进程。

## 构建与验证

面向 Windows 11，使用系统自带的 .NET Framework 4.8 系列、WPF 和 Win32。当前界面为简体中文。发布文件未做代码签名。

```powershell
.\Build.ps1 -Test
```

在 64 位 Windows 的交互式桌面运行，产物为 `bin\ResolutionMenu.exe`。测试使用隔离注册表项验证菜单、备份和恢复，通过 Windows Shell 读取菜单，用模拟模式测试切换和回退。真实主屏只做枚举及预检。重启和异常恢复均使用模拟测试，测试不会重启资源管理器。可选的升级测试分别使用本地存档的 1.0 和 1.1.0 版本。

## 许可与参考

采用 [MIT + NO CLAUDE（MITNC-1.0）](LICENSE)。该自定义许可对 Anthropic 等排除主体设有限制。完整许可随 EXE 嵌入，可在界面点击 **许可** 查看。

经典菜单设置参考 [win11-classic-context-menu](https://github.com/TongenShen/win11-classic-context-menu) 的两项注册表思路。显示模式切换使用 [ChangeDisplaySettingsExW](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw)，子菜单使用 [Windows Shell 的静态级联菜单](https://learn.microsoft.com/windows/win32/shell/creating-static-cascading-menus)。
