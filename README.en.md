# NookLoop

[繁體中文](README.md) | [English](README.en.md)

A keyboard and mouse recording and replay tool for Windows 10/11. Edit or record a sequence of actions, then repeat it in the foreground or background. The interface is in Traditional Chinese.

> **Check the rules of your game or software first.** Some games forbid macros and may ban your account. Use at your own risk.

## Demo

![NookLoop](docs/demo.png)

## Download

[Download NookLoop](https://github.com/tsuyunoha/nook-loop/releases/download/v2.1.0/NookLoop-windows-x64.zip)

## Install

1. Download and extract the ZIP file.
2. Open the `NookLoop` folder.
3. Run `NookLoop.exe`.

It needs .NET Framework 4.8 and Microsoft Edge WebView2 Runtime, already present on most PCs. It asks for administrator rights so that it can send input to games running as administrator.

## Usage

1. Click 「＋ 巨集」 (new macro) and choose a mode:
   - **Foreground** (前景執行): controls the active window and takes over your keyboard and mouse.
   - **Background** (背景執行): pick a target window; it works even when that window is covered. Not every program supports this.
2. Add commands with 「＋ 新增指令」, or click 「錄製」 (record).
3. Choose once, interval, loop or timed, then click 「執行」 (run).
4. Set a hotkey and tick 「啟用」 (enable) to start and stop with the hotkey.

Command types: key, left mouse button, wait, repeat range (repeats the next few rows), and check (runs the next few rows only when a text, color or image is found on screen).

Stop a recording with the 「停止錄製」 button at the top right, or with the macro's hotkey.

The gear button at the top left opens the settings: four themes, font size, fonts (you can import your own), the log, and backup export and import. Colors can also be edited at the top of `web/style.css`.

## Build it yourself

Install the [.NET SDK](https://dotnet.microsoft.com/download) and double-click `build.bat`. `NookLoop.exe` starts when the build succeeds.

## Old version

The old Python version is at [nook-loop-old](https://github.com/tsuyunoha/nook-loop-old). Its macro files work here: put them in `Data/macros`.

## Limitations

- Left mouse button only.
- Supported keys: A–Z, 0–9, F1–F12, arrows, SHIFT, CTRL, ALT, ENTER, SPACE, TAB, ESC, BACKSPACE, DELETE.
- In background mode the window title must match exactly, and only one window may have it.
- Background mode loads a component from `lib` into the target program. Antivirus or anti-cheat software may block it.

## Folders

| Folder | Contents |
|---|---|
| `Data` | Your macros and settings; keep it when updating |
| `web` | Interface |
| `lib` | Components |
| `src` | Source code |

The background input component uses [MinHook](src/hook/minhook/LICENSE.txt).

Bundled fonts use the SIL Open Font License 1.1; see [OFL.txt](web/fonts/OFL.txt).
