# WeTypeBridge

**Does “你好” turn into “你你好” when you dictate into an empty Codex chat on Windows?** WeTypeBridge inserts and selects one space so the transcript replaces it. You can keep your usual WeType (微信输入法) shortcut and leave Codex predictions enabled.

[Windows x64 download](https://github.com/summary0v0/WeTypeBridge/releases/latest) · [简体中文](README.md) · [MIT license](LICENSE)

## Try it without installing anything

1. Focus the empty Codex composer and type one ASCII space.
2. Press **Shift + Left Arrow** to select just that space. Leave it selected.
3. Start WeType dictation and finish as usual.

The transcript should replace the space. If that works for you, WeTypeBridge can automate the first two steps. It never removes repeated characters from your transcript, so intentional repetitions such as “人人” stay intact.

## Setup and upgrades

Use Windows 11 x64, .NET Framework 4.8 or a later 4.x release, the Windows Store Codex desktop app, and the standalone WeType input method. Configure **Left Ctrl + Left Alt + 1** on the main number row as the WeType shortcut to toggle dictation.

Download `WeTypeBridge-4.1.exe` from [Releases](https://github.com/summary0v0/WeTypeBridge/releases/latest) and keep it in a stable folder. The executable is unsigned. You can compare its SHA-256 with the release checksum or build it yourself.

**Upgrading from 4.0?** In the old tray menu, turn off **Windows 登录时启动** and exit the old version. Re-enable that option in 4.1 if you want it to start at sign-in.

Double-click the executable as a regular user to open settings. The interface is in Chinese. Click **完成** (Done) or **×** to close the window. The helper keeps running in the background without a tray icon or pop-up notifications. **Double-click the same executable again to reopen settings** for the running instance.

## Dictation

| Action | Shortcut |
| --- | --- |
| Start as usual | Press **Left Ctrl + Left Alt + 1**. Release the keys and pause briefly before speaking. |
| Prepare the empty field before starting | Press **Ctrl + Alt + 4**. Release all keys and wait for the WeType recording panel. |
| Stop either way | Press **Left Ctrl + Left Alt + 1**. |
| Append to a draft or use a different app | Use the normal WeType shortcut. |

## Settings and exit

| Setting | Behavior |
| --- | --- |
| Windows 登录时启动 | Off by default. When enabled, Windows launches the helper silently with `--background` at sign-in. |
| 原快捷键自动补位 | On by default. Turn it off to use **Ctrl + Alt + 4** alone for the workaround. |
| 备用键只选中空格 | Off by default. Turn it on to have **Ctrl + Alt + 4** prepare the space only. Then press the usual WeType shortcut to start dictation. |
| 简易模式 | Applies only to **Ctrl + Alt + 4**. After you confirm the warning, this mode checks the foreground app but skips field and content checks. It can overwrite a selection. Only use it when you know the empty chat field has focus. |

The first three settings persist. The two shortcut preferences are stored in `%LOCALAPPDATA%\WeTypeBridge\settings.ini`. Simple mode and pause reset when the helper restarts.

Click **暂停适配** to pause or **恢复适配** to resume. To stop the background process, click **退出助手**. To uninstall, disable sign-in launch, exit the helper and delete the executable. If you moved it, remove the old `WeTypeBridge-Codex.lnk` from `shell:startup`.

## Scope and troubleshooting

This independent workaround leaves both applications unchanged. It recognizes the `OpenAI.Codex` Windows package and a limited set of Chinese and English composer labels. The original shortcut worked in a live test of **4.0** with Windows 11, Codex `26.1218.14179.0` and WeType `3.0.4.16`. Version 4.1 uses the same [Engine.cs](Engine.cs). Results may vary with app versions, locales and recognition timing.

The automatic path checks the state of a fixed shortcut and Windows microphone-use metadata for WeType. When dictation starts, it checks that the same empty composer still has focus before sending Space and Shift + Left Arrow. It does not look for a Tab suggestion.

- If the first transcript arrives too soon, use **Ctrl + Alt + 4** to prepare the selection before starting dictation.
- Avoid pressing **Ctrl + Alt + 4** with text selected. Keep focus in the composer until dictation starts. Cancellation may leave a selected space. The utility never sends Enter, Backspace or Delete.
- If the space is selected and recording has not started, press the WeType shortcut yourself.
- If the helper does not recognize the composer, click the empty chat field and try again. Double-click the executable and open **诊断记录** in settings to review diagnostics.

## Privacy

Windows UI Automation may return the entire current editor value in memory to check whether it is empty. WeTypeBridge does not save that text, access the clipboard, capture audio or screenshots, or make network requests. WeType handles speech recognition.

The local log at `%LOCALAPPDATA%\WeTypeBridge\status.log` records timestamps, triggers, stages, results, simulated actions and timing. Once it exceeds 24,000 bytes, the next write clears old entries. You can delete the file. Review any diagnostic lines before sharing them.

## Build

Run the following from the repository root in Windows PowerShell 5.1.

```powershell
.\Build.ps1
```

The script uses the local x64 .NET Framework compiler, runs mock checks, builds `WeTypeBridge-4.1.exe` and prints its SHA-256. It does not download packages, start the helper or set up automatic sign-in launch.

Checks cover app targeting, focus, empty fields and key sequences. Version 4.1 adds launch and preference tests. To verify real dictation, try “你好” and “人人都能用” in an empty composer, an existing draft and another app. Check for extra spaces, unintended duplicates and dropped intentional repetitions.

| File | Purpose |
| --- | --- |
| [Engine.cs](Engine.cs) | Composer recognition, triggers and key sequences |
| [Bridge.cs](Bridge.cs) | Background operation, voice status, sign-in launch and local logs |
| [Settings.cs](Settings.cs) | Settings window and controls |
| [Session.cs](Session.cs) | Single-instance behavior, silent startup and preferences |
| [Checks.cs](Checks.cs) | Simulated tests without real keyboard input |
| [Build.ps1](Build.ps1) | Local build and test script |
