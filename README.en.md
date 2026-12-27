![ResolutionMenu — switch resolutions from the Windows desktop](docs/cover.svg)

<p align="center"><a href="README.md">简体中文</a>　·　<b>English</b></p>

<h1 align="center">ResolutionMenu</h1>

<p align="center">Put your favorite display modes on the Windows desktop context menu. Set them up once and they survive a restart.</p>
<p align="center"><a href="https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe"><b>Download the single EXE</b></a>　·　<a href="https://github.com/INEEDBUG/ResolutionMenu/releases">Releases</a>　·　<a href="LICENSE">MITNC-1.0</a></p>

## Why I made this

I use **1920 × 1080** for everyday work. Before I launch **VALORANT**, I switch the entire Windows desktop to **1568 × 1080** so that my display setup stretches the picture to fill the screen.

I had already disabled the monitor in Device Manager on my particular setup. I still had to open Display settings, find one resolution in a long list, and do it all over again after playing. What I really wanted was the convenience of an archive utility’s context menu. Right-click the desktop and find both choices right there.

That became ResolutionMenu. Pick your own resolutions, close the app, and the shortcuts stay where you left them.

> You can leave your monitor enabled. The utility changes the primary display mode. Your graphics driver and monitor control whether the picture stretches or keeps its aspect ratio.

## First run

1. Start at your everyday resolution and open [ResolutionMenu.exe](https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe). The first save records your current resolution and refresh rate.
2. Choose up to 14 resolutions from the modes available on your primary display. On first run, the app preselects the current mode, 1920 × 1080 and 1568 × 1080 where available.
3. Optionally check **右键直接显示经典菜单** to open the classic menu directly. Click **保存到右键菜单** to save. This step leaves the screen resolution unchanged.
4. Right-click an empty spot on the desktop and choose **切换分辨率** (Switch resolution). If Windows 11 shows the compact menu, choose **Show more options** or use Shift + right-click.

<p align="center"><img src="docs/settings.png" width="794" alt="ResolutionMenu settings in Simplified Chinese, with two selected resolutions, a menu preview and the classic menu option"></p>
<p align="center"><sub>The interface is in Simplified Chinese. This example uses simulated resolutions and refresh rates. Your driver supplies the actual list.</sub></p>

## Getting back to normal

| What you want | Where to find it |
| --- | --- |
| Return to your everyday display mode | Right-click the desktop → **切换分辨率** → **恢复日常分辨率**. The menu stays installed. |
| Change the shortcuts | Open **管理分辨率…**, edit the selection and save. Your original mode stays on record. |
| Undo the classic menu option alone | Uncheck **右键直接显示经典菜单** and save. |
| Remove the utility | In the settings window, click **恢复 Windows 原状**. Confirm to restore the first saved display mode, undo the app’s classic menu changes, and remove its menu and installed copy. |

After switching modes, confirm within **15 seconds**. If you close the prompt, choose to revert or let the timer expire, the app attempts to restore the previous mode. If the original mode is no longer available during uninstall, you can keep the current mode and remove just the utility.

## How it works

- **Primary display and refresh rate.** The app enumerates and validates modes through Windows. It prefers your current refresh rate, then the closest available one. A switch is temporary, so it leaves your Windows startup resolution alone. The menu and the recorded everyday mode persist.
- **Missing a resolution?** Check that Windows offers it for the primary display, then click **重新检测** (Rescan). ResolutionMenu leaves custom timings, GPU scaling and game files alone.
- **Optional classic menu.** Off by default. It affects the current account’s desktop, file and folder context menus. A Windows update may change how this option works.
- **Restart Explorer.** After a change to the context menu style, including during reset, you can restart Explorer when prompted. You can also click **重启资源管理器…** at the bottom of settings later or sign out and back in. No PC reboot is required.
- **Finish file operations first.** Wait for copies, moves, deletions and extractions to finish. The desktop and taskbar will briefly disappear, and folder windows may close. The app stops if it detects an Explorer file operation or confirmation dialog.
- **Existing settings.** The app records the prior state of two per-user registry entries. It preserves existing classic menu overrides and refuses to overwrite conflicting values from another program. Reset removes only changes made by ResolutionMenu.
- **One executable.** On first save, the app copies itself to <code>%LOCALAPPDATA%\ResolutionMenu</code> and registers the menu for your account. You can move the downloaded file elsewhere. There is no startup task, resident service or online updater. When uninstalling from the installed copy, Windows PowerShell runs briefly to verify and remove that copy after it exits. Your download stays untouched.

> If the new desktop starts but the taskbar hangs, the app may offer to end the old Explorer process. The default is **No**. Choose **Yes** only after all file operations have finished. The app rechecks the processes and windows before ending the old process.

## Build and verify

Designed for Windows 11. Uses the .NET Framework 4.8 family, WPF and Win32. The executable is unsigned.

```powershell
.\Build.ps1 -Test
```

Run from an interactive 64-bit Windows desktop. The build produces `bin\ResolutionMenu.exe`. Tests use isolated registry keys, ask the Windows Shell to parse the menu and simulate mode changes and rollback. Live display tests only enumerate and validate modes. The restart and recovery tests use simulations and leave Explorer running. Optional upgrade tests use locally archived 1.0 and 1.1.0 executables.

## License and references

[MIT + NO CLAUDE (MITNC-1.0)](LICENSE) is a custom license with exclusions for Anthropic and related parties. The executable embeds the complete license. Click **许可** in the settings window to read it.

The classic menu option draws on the two-key approach documented by [win11-classic-context-menu](https://github.com/TongenShen/win11-classic-context-menu). The utility uses [ChangeDisplaySettingsExW](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw) and [static cascading menus in the Windows Shell](https://learn.microsoft.com/windows/win32/shell/creating-static-cascading-menus).
