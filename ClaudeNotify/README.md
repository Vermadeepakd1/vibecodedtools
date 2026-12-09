# ClaudeNotify

Smart Windows Toast notifications, custom sounds, and spoken permission alerts for **Claude Code** — built with pure PowerShell and native Windows APIs (zero dependencies).

## Features

- **Clickable Windows Toast Notifications:**
  - Shows your project folder name, active Git branch, turn duration (`Done in 14s`), and a clean snippet of Claude's reply or tool prompt.
  - Clicking the Toast triggers `claude-focus://` to bring your matching editor/terminal window (`Antigravity`, `Windows Terminal`, `VS Code`, `Cursor`, `WezTerm`, `Alacritty`, `PowerShell`) to the foreground.
- **Smart Sound & Focus Awareness:**
  - Plays distinct Windows chimes for `Stop`, `Notification`, `PermissionRequest`, and `PostToolUseFailure` (or your own `.wav`/`.mp3` file).
  - Automatically mutes non-urgent sounds when your editor/terminal is already focused, or for quick `< 5s` turns.
  - Includes a `4s` cooldown on `ToolFailure` so rapid consecutive tool errors don't spam alerts.
- **Spoken TTS Voice Alerts on Permission Prompts:**
  - Uses Windows Speech Synthesis (`System.Speech`) to announce urgent `PermissionRequest` prompts (e.g., *"Permission needed for Bash"*) even when your editor isn't focused.
- **Quick Mute Toggle & Status:**
  - Mute/unmute or check status anytime without editing `settings.json`.

## Install (1 Command)

```powershell
git clone https://github.com/Vermadeepakd1/vibecodedtools.git
cd vibecodedtools\ClaudeNotify
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

What `install.ps1` does:
1. Copies `notify.ps1` to `%USERPROFILE%\.claude\notify.ps1`.
2. Safely backs up `%USERPROFILE%\.claude\settings.json` and adds the 5 Claude Code hooks (`UserPromptSubmit`, `Notification`, `Stop`, `PermissionRequest`, `PostToolUseFailure`) without overwriting your existing settings.
3. Registers the `claude-focus://` URL protocol under `HKCU\Software\Classes\claude-focus` (no admin required) so clicking a Toast focuses your editor.

## Usage & Commands

Test a notification & sound manually:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.claude\notify.ps1" -Event Stop -ForceSound
```

Mute / unmute all sounds:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.claude\notify.ps1" -Event ToggleMute
```

Check current configuration status:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.claude\notify.ps1" -Event Status
```

## Customization

Edit the top configuration block in `%USERPROFILE%\.claude\notify.ps1`:
- `$DefaultStopPreset`: `"ding"` | `"chime"` | `"bell"` | `"success"` | `"error"` | `"custom"`
- `$CustomSoundPath`: Path to any `.wav` or `.mp3` file when using `"custom"`
- `$MuteSoundWhenFocused`: `$true` / `$false`
- `$MinSecondsForSound`: Minimum turn duration (seconds) before playing `Stop` sound when focused
- `$EnableVoiceOnPermission` / `$EnableVoiceOnStop`: Enable/disable Windows TTS voice alerts

## Uninstall

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```
