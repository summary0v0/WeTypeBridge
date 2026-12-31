# WeTypeBridge

**Does “你好” turn into “你你好” when you dictate into an empty Codex chat on Windows?** This tray utility prepares the editor for WeType (微信输入法) voice input while keeping Codex predictions enabled.

[Windows x64 download](https://github.com/summary0v0/WeTypeBridge/releases/latest) · [简体中文](README.md) · [MIT license](LICENSE)

## Try it without installing anything

1. Focus the empty Codex composer and type one ASCII space.
2. Press **Shift + Left Arrow** to select just that space. Leave it selected.
3. Start WeType dictation and finish as usual.

The transcript should replace the space. If that works for you, WeTypeBridge can automate the first two steps. It never removes repeated characters from your transcript, so intentional repetitions such as “人人” stay intact.

## Setup

Use Windows 11 x64, .NET Framework 4.8 or a later 4.x release, the Windows Store Codex desktop app, and the standalone WeType input method. Configure **Left Ctrl + Left Alt + 1** on the main number row as the WeType shortcut to toggle dictation.

Download `WeTypeBridge-4.exe` from [Releases](https://github.com/summary0v0/WeTypeBridge/releases/latest), keep it in a stable folder, and run it as a regular user. The executable is unsigned. You can compare its SHA-256 with the release checksum or build it yourself. Look for a microphone in the notification area. The tray menu is in Chinese.

| Action | Shortcut |
| --- | --- |
| Start as usual | Press **Left Ctrl + Left Alt + 1**. Release the keys and pause briefly before speaking. |
| Prepare the empty field before starting | Press **Ctrl + Alt + 4**. Release all keys and wait for the WeType recording panel. |
| Stop either way | Press **Left Ctrl + Left Alt + 1**. |
| Append to a draft or use a different app | Use the normal WeType shortcut. |

Right-click the tray icon and enable **Windows 登录时启动** to run at sign-in. This is opt-in. To uninstall, uncheck it, exit the tray app and delete the executable. If you moved the file, remove `WeTypeBridge-Codex.lnk` from `shell:startup`.

## Scope and troubleshooting

This independent workaround leaves both applications unchanged. It recognizes the `OpenAI.Codex` Windows package and a limited set of Chinese and English composer labels. The original shortcut worked in a live test with Windows 11, Codex `26.1218.14179.0` and WeType `3.0.4.16`. Other versions, locales and recognition timing may differ.

The automatic path checks the state of a fixed shortcut and Windows microphone-use metadata for WeType. When dictation starts, it checks that the same empty composer still has focus before sending Space and Shift + Left Arrow. It does not look for a Tab suggestion.

- If the first transcript arrives too soon, use **4** to prepare the selection before triggering dictation. Uncheck **原快捷键 Ctrl + Alt + 1 自动补位** to use only this fallback.
- Avoid pressing **4** with text selected. Keep focus in the composer until dictation starts. Cancellation may leave a selected space. The utility never sends Enter, Backspace or Delete.
- If the space is selected and recording has not started, press the WeType shortcut yourself. **只选中空格** lets you do this every time.
- Double-click the icon to see recent results. **简易模式** skips field and content checks for shortcut 4. Use it only after personally confirming that the focused Codex chat field is empty. It can overwrite a selection in another part of the app. Only the sign-in setting persists.

## Privacy

Windows UI Automation may return the entire current editor value in memory to check whether it is empty. WeTypeBridge does not save that text, access the clipboard, capture audio or screenshots, or make network requests. WeType handles speech recognition.

The local log at `%LOCALAPPDATA%\WeTypeBridge\status.log` records timestamps, triggers, stages, results, simulated actions and timing. Once it exceeds 24,000 bytes, the next write clears old entries. You can delete the file. Review any diagnostic lines before sharing them.

## Build

Run the following from the repository root in Windows PowerShell 5.1.

```powershell
.\Build.ps1
```

The script uses the local x64 .NET Framework compiler, runs 64 mock checks, builds `WeTypeBridge-4.exe` and prints its SHA-256. It does not download packages, start the tray app or set up automatic sign-in launch.

[Engine.cs](Engine.cs) contains the targeting and input logic. [Tray.cs](Tray.cs) handles the tray, voice status, sign-in and diagnostics. [Checks.cs](Checks.cs) exercises simulated application, focus and key sequences. To verify real dictation, try “你好” and “人人都能用” in an empty composer, an existing draft and another app. Check for extra spaces, unintended duplicates and dropped intentional repetitions.
