![ResolutionMenu — switch resolutions from the Windows desktop](docs/cover.svg)

<p align="center"><a href="README.md">简体中文</a>　·　<b>English</b></p>

<h1 align="center">ResolutionMenu</h1>

<p align="center">Put your favorite display modes on the Windows desktop context menu. Set them up once and they survive a restart.</p>
<p align="center"><a href="https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe"><b>Download the single EXE</b></a>　·　<a href="#background-activity-and-memory-usage">Memory usage</a>　·　<a href="https://github.com/INEEDBUG/ResolutionMenu/releases">Releases</a>　·　<a href="LICENSE">MITNC-1.0</a></p>

## Why I made this

I use **1920 × 1080** for everyday work. Before I launch **VALORANT**, I switch the entire Windows desktop to **1568 × 1080** so that my display setup stretches the picture to fill the screen.

I had already disabled the monitor in Device Manager on my particular setup. I still had to open Display settings, find one resolution in a long list, and do it all over again after playing. What I really wanted was the convenience of an archive utility’s context menu. Right-click the desktop and find both choices right there.

That became ResolutionMenu. Pick your own resolutions, close the app, and the shortcuts stay where you left them.

> You can leave your monitor enabled. The utility changes the primary display mode. Your graphics driver and monitor control whether the picture stretches or keeps its aspect ratio.

## First run

1. Open [ResolutionMenu.exe](https://github.com/INEEDBUG/ResolutionMenu/releases/latest/download/ResolutionMenu.exe). The first time you save, the app records **the primary display’s current resolution and refresh rate** for use during uninstall.
2. Select up to 14 desktop shortcuts on the left. Under **日常分辨率** (Everyday mode), choose a resolution and refresh rate or click **使用当前分辨率** (Use current mode).
3. To skip **Show more options** on Windows 11, optionally check **右键直接显示经典菜单**. Click **保存到右键菜单** to save. Your display stays as it is.
4. Right-click an empty spot on the desktop and choose **切换分辨率** (Switch resolution). If you see the compact menu, choose **Show more options** or hold Shift while right-clicking.

<p align="center"><img src="docs/settings.png" width="794" alt="ResolutionMenu settings with desktop shortcuts and an everyday mode on the left, a menu preview and the original mode on the right"></p>
<p align="center"><sub>The settings window is in Simplified Chinese. This example uses simulated modes. Windows and your graphics driver supply the actual list.</sub></p>

**Upgrading from an earlier release?** Open the new EXE, check your choices and save once. Your original display mode becomes the default everyday mode. You can then change the everyday mode as often as you like. The original record stays in place until uninstall.

## Getting back to normal

Suppose you work at **1920 × 1080 at 144 Hz** and play at **1568 × 1080**. You can check just the gaming resolution on the left and set your everyday mode to 1920 × 1080 at 144 Hz.

| What you want | Where to find it |
| --- | --- |
| Get ready to play | Right-click the desktop → **切换分辨率** → **1568 × 1080**. |
| Switch back after playing | Choose **恢复日常分辨率** to restore your everyday resolution and refresh rate. The menu stays installed. |
| Edit shortcuts or the everyday mode | Open **管理分辨率…**, adjust the settings and save. The everyday mode has its own slot outside the 14 shortcuts. |
| Undo the classic menu setting | Uncheck **右键直接显示经典菜单** and save. |
| Uninstall and reset | Click **恢复 Windows 原状**. The app attempts to restore the mode recorded on first save, undoes its menu changes and removes the installed copy. If that mode is unavailable, you can keep the current display mode and remove just the tool. |

## Background activity and memory usage

**The menu works without a background process.** On first save, the app copies itself to `%LOCALAPPDATA%\ResolutionMenu` and registers the menu and its commands in your account’s registry. Windows Explorer displays the menu. When you choose a command, Windows launches the installed copy. That process exits when the switch finishes or you close settings. The menu survives a reboot without a startup task.

We tested **v1.3.0** in three separate runs using an isolated desktop on a single 64-bit Windows 11 PC. Once the settings window settled, its private working set was about **27 MiB** of RAM. Each row shows the last sample before we closed the window.

| Time with settings open | Private working set | Total working set (includes shared pages) | App processes after closing |
| --- | ---: | ---: | ---: |
| 5 seconds | 27.20 MiB | 87.61 MiB | 0 |
| 6 seconds | 27.03 MiB | 87.41 MiB | 0 |
| 12 seconds | 26.97 MiB | 87.35 MiB | 0 |

The total already includes the private working set, so the two columns should not be added together. These figures cover the settings window only. The confirmation dialog and Explorer’s own menu overhead were not measured separately. Results may vary by PC.

## How it works

| Feature | What happens behind the scenes |
| --- | --- |
| Display detection | Windows lists the modes your graphics driver offers for the primary display. Shortcuts group modes by resolution and prefer the current refresh rate, then the closest available rate. You can specify a rate for the everyday mode. Click **重新检测** to rescan after changing displays. |
| Switching and rollback | Windows tests the requested mode before applying it temporarily. If you close the prompt, choose to revert or let **15 seconds** pass without confirmation, the app tries to restore the mode you were just using. Your Windows startup resolution stays unchanged. |
| Two restore options | **恢复日常分辨率** uses your most recently saved everyday mode. **恢复 Windows 原状** uses the original mode captured on first save. Switching to a game resolution leaves both records intact. |
| Classic context menu | When enabled, the app records the previous state of two per-user registry entries before changing them. This affects the desktop, files and folders. Disabling the option or uninstalling reverses only the app’s own changes. Windows updates may affect the result. |
| Restarting Explorer | Accept the prompt after changing the menu style, or click **重启资源管理器…**. After confirmation, the app rechecks which process owns the desktop and taskbar, ends that process directly, then waits for Windows to restart it. If both windows are missing, it starts Explorer once. It checks that the desktop and taskbar respond. |
| Cleanup | The app checks the path and file hash before removing its copy. When you uninstall from the installed copy, Windows PowerShell briefly runs to finish cleanup after the app exits. Your original download stays intact. |

> [!WARNING]
> Finish copying, moving, deleting or extracting files before restarting Explorer. The app blocks a restart when it detects a known file operation or confirmation window, but it cannot detect every task. Your desktop and taskbar briefly disappear, and folder windows may close. You can choose **No** and sign out and back in later.

**Missing a resolution?** Check that Windows offers it for the primary display, then click **重新检测**. The app leaves custom timings, GPU scaling and game files alone.

## Build and verify

Designed for Windows 11. Uses the .NET Framework 4.8 family, WPF and Win32. The executable is unsigned.

```powershell
.\Build.ps1 -Test
```

Run from an interactive 64-bit Windows desktop. The build produces `bin\ResolutionMenu.exe`. Tests use isolated registry keys, ask Windows Shell to parse the menu, and enumerate and validate live display modes without switching. The restart test ends a dedicated test child process and simulates desktop recovery. It leaves the actual Explorer running. Optional upgrade tests use locally archived 1.0, 1.1.0 and 1.2.0 executables.

## License and references

[MIT + NO CLAUDE (MITNC-1.0)](LICENSE) is a custom license with exclusions for Anthropic and related parties. The executable embeds the complete license. Click **许可** in the settings window to read it.

The classic menu option draws on the two-key approach documented by [win11-classic-context-menu](https://github.com/TongenShen/win11-classic-context-menu). The utility uses [ChangeDisplaySettingsExW](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-changedisplaysettingsexw) and [static cascading menus in the Windows Shell](https://learn.microsoft.com/windows/win32/shell/creating-static-cascading-menus).
