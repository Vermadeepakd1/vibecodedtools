param(
    [ValidateSet("Start", "Stop", "Notification", "PermissionRequest", "ToolFailure", "Focus", "ToggleMute", "Status")]
    [string]$Event = "Stop",
    [string]$Sound = "",
    [double]$Volume = 0.85,
    [string]$FocusUri = "",
    [switch]$ForceSound,
    [switch]$Voice
)

$ErrorActionPreference = "SilentlyContinue"

# ── Configuration ─────────────────────────────────────────────────────────────
$DefaultStopPreset       = "chime"   # "ding" | "chime" | "bell" | "success" | "error" | "custom"
$CustomSoundPath         = ""        # e.g. "C:\Users\you\Music\done.wav" or .mp3
$MuteSoundWhenFocused    = $true     # Mute sound if your editor / terminal is the active window
$MinSecondsForSound      = 5         # Suppress Stop sound for fast replies (<5s) when focused
$ToolFailureCooldownSec  = 4         # Prevent rapid repeated chimes if multiple tools fail
$EnableVoiceOnPermission = $true     # Speak urgent PermissionRequest prompts via Windows TTS
$EnableVoiceOnStop       = $false    # Speak short summary when Stop completes
$FocusedProcessRegex     = 'Antigravity|WindowsTerminal|^Code$|^Cursor$|^wezterm|^alacritty|^pwsh$|^powershell$|^cmd$'
# ──────────────────────────────────────────────────────────────────────────────

$claudeDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $claudeDir) { $claudeDir = Join-Path $env:USERPROFILE ".claude" }
$muteFlag = Join-Path $claudeDir "notify.muted"

if ($Event -eq "ToggleMute") {
    if (Test-Path $muteFlag) {
        Remove-Item $muteFlag -Force
        Write-Output "Claude notifications UNMUTED"
    } else {
        Set-Content -Path $muteFlag -Value (Get-Date).ToString("o") -Encoding UTF8
        Write-Output "Claude notifications MUTED ($muteFlag)"
    }
    exit 0
}

if ($Event -eq "Status") {
    $muted = Test-Path $muteFlag
    Write-Output ("Muted: {0} | MuteWhenFocused: {1} | MinSecondsForSound: {2}s | VoiceOnPermission: {3}" -f $muted, $MuteSoundWhenFocused, $MinSecondsForSound, $EnableVoiceOnPermission)
    exit 0
}

# Handle claude-focus:// click-to-focus protocol activation
if ($Event -eq "Focus") {
    $preferredProject = ""
    if ($FocusUri -match 'project=([^&]+)') {
        $preferredProject = [Uri]::UnescapeDataString($Matches[1])
    }

    try {
        Add-Type @"
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
public static class WinActivateHelper {
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int cap);

    public static bool Focus(string procRegex, string preferred) {
        IntPtr best = IntPtr.Zero;
        IntPtr fallback = IntPtr.Zero;
        EnumWindows((h, lp) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(512);
            GetWindowText(h, sb, 512);
            string title = sb.ToString();
            if (string.IsNullOrWhiteSpace(title)) return true;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == 0) return true;
            string pname = "";
            try { pname = Process.GetProcessById((int)pid).ProcessName; } catch { return true; }
            if (Regex.IsMatch(pname, procRegex, RegexOptions.IgnoreCase) ||
                title.IndexOf("Antigravity", StringComparison.OrdinalIgnoreCase) >= 0) {
                if (fallback == IntPtr.Zero) fallback = h;
                if (!string.IsNullOrWhiteSpace(preferred) &&
                    title.IndexOf(preferred, StringComparison.OrdinalIgnoreCase) >= 0) {
                    best = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);

        IntPtr target = best != IntPtr.Zero ? best : fallback;
        if (target == IntPtr.Zero) return false;
        if (IsIconic(target)) ShowWindow(target, 9);
        return SetForegroundWindow(target);
    }
}
"@
        $focused = [WinActivateHelper]::Focus($FocusedProcessRegex, $preferredProject)
        if (-not $focused) {
            $ws = New-Object -ComObject WScript.Shell
            if ($preferredProject) { [void]$ws.AppActivate($preferredProject) }
            [void]$ws.AppActivate("Antigravity")
        }
    } catch {}
    exit 0
}

function Clean-Snippet([string]$text, [int]$maxLen = 140) {
    if ([string]::IsNullOrWhiteSpace($text)) { return "" }
    $clean = $text -replace '```[\s\S]*?```', ' [code] '
    $clean = $clean -replace '[`*_#>\[\]]', ''
    $clean = ($clean -replace '\s+', ' ').Trim()
    if ($clean.Length -gt $maxLen) {
        return $clean.Substring(0, $maxLen - 3).TrimEnd() + "..."
    }
    return $clean
}

function Format-Duration([double]$sec) {
    if ($sec -lt 1) { return "<1s" }
    $s = [int][Math]::Round($sec)
    if ($s -lt 60) { return "${s}s" }
    $m = [int][Math]::Floor($s / 60)
    $rem = $s % 60
    if ($m -lt 60) { return "${m}m ${rem}s" }
    $h = [int][Math]::Floor($m / 60)
    $remM = $m % 60
    return "${h}h ${remM}m"
}

function Get-SafeTag([string]$sessionId) {
    if ([string]::IsNullOrWhiteSpace($sessionId)) { return "default" }
    $clean = ($sessionId -replace '[^a-zA-Z0-9]', '')
    if (-not $clean) { return "default" }
    if ($clean.Length -gt 16) { return $clean.Substring(0, 16) }
    return $clean
}

function Test-EditorFocused([string]$regex) {
    try {
        if (-not ("WinFocusCheck" -as [type])) {
            Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class WinFocusCheck {
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
}
"@
        }
        $hwnd = [WinFocusCheck]::GetForegroundWindow()
        if ($hwnd -eq [IntPtr]::Zero) { return $false }
        [uint32]$fgPid = 0
        [void][WinFocusCheck]::GetWindowThreadProcessId($hwnd, [ref]$fgPid)
        if ($fgPid -eq 0) { return $false }
        $proc = Get-Process -Id $fgPid -ErrorAction SilentlyContinue
        if ($proc -and ($proc.ProcessName -match $regex)) {
            return $true
        }
        $sb = New-Object System.Text.StringBuilder 256
        [void][WinFocusCheck]::GetWindowText($hwnd, $sb, 256)
        if ($sb.ToString() -match 'Antigravity|Visual Studio Code') {
            return $true
        }
    } catch {}
    return $false
}

# Read JSON payload passed by Claude Code on stdin (non-blocking if run manually)
$payload = $null
if ([Console]::IsInputRedirected) {
    $rawStdin = [Console]::In.ReadToEnd()
    if (-not [string]::IsNullOrWhiteSpace($rawStdin)) {
        try { $payload = $rawStdin | ConvertFrom-Json } catch {}
    }
}

$safeTag = Get-SafeTag ($payload.session_id)
$timerFile = Join-Path $env:TEMP ("claude-turn-" + $safeTag + ".ts")

# Handle turn start timestamp (UserPromptSubmit): fast exit, zero stdout
if ($Event -eq "Start") {
    $nowUnixMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    [System.IO.File]::WriteAllText($timerFile, [string]$nowUnixMs)
    exit 0
}

# Measure elapsed time since UserPromptSubmit (if available)
$elapsedSec = -1.0
if (Test-Path $timerFile) {
    $rawTs = (Get-Content $timerFile -Raw).Trim()
    [long]$startMs = 0
    if ([long]::TryParse($rawTs, [ref]$startMs)) {
        $elapsedSec = ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - $startMs) / 1000.0
    }
    if ($Event -eq "Stop") {
        Remove-Item $timerFile -Force -ErrorAction SilentlyContinue
    }
}

# Cooldown check for ToolFailure so rapid consecutive tool errors don't spam
if ($Event -eq "ToolFailure" -and -not $ForceSound) {
    $failFile = Join-Path $env:TEMP ("claude-fail-" + $safeTag + ".ts")
    $nowMs = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
    if (Test-Path $failFile) {
        [long]$lastFailMs = 0
        if ([long]::TryParse((Get-Content $failFile -Raw).Trim(), [ref]$lastFailMs)) {
            if ((($nowMs - $lastFailMs) / 1000.0) -lt $ToolFailureCooldownSec) {
                exit 0
            }
        }
    }
    [System.IO.File]::WriteAllText($failFile, [string]$nowMs)
}

# Resolve project folder & active git branch for Toast title
$projectName = ""
$branchName = ""
if ($payload -and $payload.cwd -and (Test-Path $payload.cwd)) {
    $projectName = Split-Path -Path $payload.cwd -Leaf
    $gitOut = & git -C $payload.cwd rev-parse --abbrev-ref HEAD 2>$null
    if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($gitOut)) {
        $branchName = $gitOut.Trim()
    }
}

$title = if ($projectName -and $branchName) {
    "Claude Code - $projectName ($branchName)"
} elseif ($projectName) {
    "Claude Code - $projectName"
} else {
    "Claude Code"
}

$presets = @{
    "ding"    = "C:\Windows\Media\ding.wav"
    "chime"   = "C:\Windows\Media\chimes.wav"
    "bell"    = "C:\Windows\Media\notify.wav"
    "success" = "C:\Windows\Media\tada.wav"
    "error"   = "C:\Windows\Media\chord.wav"
}

$voicePhrase = ""
switch ($Event) {
    "Stop" {
        $chosen = if ($Sound) { $Sound } else { $DefaultStopPreset }
        $snippet = if ($payload) { Clean-Snippet $payload.last_assistant_message 130 } else { "" }
        $durLabel = if ($elapsedSec -ge 0) { "Done in $(Format-Duration $elapsedSec)" } else { "" }
        $message = if ($durLabel -and $snippet) {
            "$durLabel - $snippet"
        } elseif ($durLabel) {
            $durLabel
        } elseif ($snippet) {
            $snippet
        } else {
            "Task completed"
        }
        $voicePhrase = if ($projectName) { "Claude finished in $projectName" } else { "Claude task completed" }
    }
    "PermissionRequest" {
        $chosen = if ($Sound) { $Sound } else { "bell" }
        $tool = if ($payload -and $payload.tool_name) { $payload.tool_name } else { "Tool" }
        $detail = ""
        if ($payload -and $payload.tool_input) {
            if ($payload.tool_input.command) {
                $detail = Clean-Snippet $payload.tool_input.command 90
            } elseif ($payload.tool_input.file_path) {
                $detail = Split-Path -Path $payload.tool_input.file_path -Leaf
            } elseif ($payload.tool_input.description) {
                $detail = Clean-Snippet $payload.tool_input.description 90
            }
        }
        $message = if ($detail) { "Approve ${tool}: $detail" } else { "Permission requested for $tool" }
        $voicePhrase = "Permission needed for $tool"
    }
    "ToolFailure" {
        $chosen = if ($Sound) { $Sound } else { "error" }
        $tool = if ($payload -and $payload.tool_name) { $payload.tool_name } else { "Tool" }
        $errSnippet = if ($payload -and $payload.error) { Clean-Snippet $payload.error 105 } else { "Execution error" }
        $message = "${tool} failed: $errSnippet"
        $voicePhrase = "$tool failed"
    }
    "Notification" {
        $chosen = if ($Sound) { $Sound } else { "ding" }
        $snippet = if ($payload) { Clean-Snippet $payload.message 140 } else { "" }
        $message = if ($snippet) { $snippet } else { "Needs your attention" }
        $voicePhrase = "Claude needs your input"
    }
}

$soundFile = if ($chosen -eq "custom" -and $CustomSoundPath) {
    $CustomSoundPath
} elseif ($presets.ContainsKey($chosen)) {
    $presets[$chosen]
} else {
    $presets["chime"]
}

# 1. Show/update clickable Windows Toast notification (click focuses your editor/terminal)
try {
    [Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
    [Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null

    $appId = "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe"
    $launchUri = "claude-focus://focus?project=" + [Uri]::EscapeDataString($projectName)
    $xml = New-Object Windows.Data.Xml.Dom.XmlDocument
    $escapedTitle = [System.Security.SecurityElement]::Escape($title)
    $escapedMsg = [System.Security.SecurityElement]::Escape($message)
    $escapedLaunch = [System.Security.SecurityElement]::Escape($launchUri)
    $xml.LoadXml("<toast launch='$escapedLaunch' activationType='protocol'><visual><binding template='ToastText02'><text id='1'>$escapedTitle</text><text id='2'>$escapedMsg</text></binding></visual><audio silent='true'/></toast>")
    $toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
    $toast.Tag = $safeTag
    $toast.Group = "claude-code"
    [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($appId).Show($toast)
} catch {}

# 2. Decide whether sound/voice should play
$isMuted = Test-Path $muteFlag
$shouldPlayAudio = $true

if (-not $ForceSound) {
    if ($isMuted) {
        $shouldPlayAudio = $false
    } elseif ($Event -ne "PermissionRequest") {
        $isFocused = if ($MuteSoundWhenFocused) { Test-EditorFocused $FocusedProcessRegex } else { $false }
        if ($isFocused) {
            $shouldPlayAudio = $false
        } elseif ($Event -eq "Stop" -and $elapsedSec -ge 0 -and $elapsedSec -lt $MinSecondsForSound) {
            $shouldPlayAudio = $false
        }
    }
}

if (-not $shouldPlayAudio) {
    exit 0
}

# 3. Play notification sound via WPF MediaPlayer (supports .mp3/.wav + volume), with SoundPlayer fallback
$played = $false
if ($soundFile -and (Test-Path $soundFile)) {
    try {
        Add-Type -AssemblyName PresentationCore
        $mp = New-Object System.Windows.Media.MediaPlayer
        $mp.Volume = [Math]::Max(0.0, [Math]::Min(1.0, $Volume))
        $mp.Open([Uri]$soundFile)
        $mp.Play()

        for ($i = 0; $i -lt 20 -and -not $mp.NaturalDuration.HasTimeSpan; $i++) {
            Start-Sleep -Milliseconds 50
        }
        $waitMs = 1200
        if ($mp.NaturalDuration.HasTimeSpan) {
            $waitMs = [Math]::Min(2500, [int]$mp.NaturalDuration.TimeSpan.TotalMilliseconds + 150)
        }
        Start-Sleep -Milliseconds $waitMs
        $mp.Close()
        $played = $true
    } catch {}

    if (-not $played -and $soundFile.EndsWith(".wav", [StringComparison]::OrdinalIgnoreCase)) {
        try {
            $sp = New-Object System.Media.SoundPlayer $soundFile
            $sp.PlaySync()
            $played = $true
        } catch {}
    }
}

if (-not $played) {
    [System.Media.SystemSounds]::Asterisk.Play()
    [Console]::Beep(880, 220)
}

# 4. Optional spoken voice alert
$shouldSpeak = $Voice -or
    ($Event -eq "PermissionRequest" -and $EnableVoiceOnPermission) -or
    ($Event -eq "Stop" -and $EnableVoiceOnStop)

if ($shouldSpeak -and $voicePhrase) {
    try {
        Add-Type -AssemblyName System.Speech
        $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
        $zira = $synth.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Name -like "*Zira*" } | Select-Object -First 1
        if ($zira) { $synth.SelectVoice($zira.VoiceInfo.Name) }
        $synth.Rate = 1
        $synth.Volume = [int][Math]::Round([Math]::Max(0.0, [Math]::Min(1.0, $Volume)) * 100)
        $synth.Speak($voicePhrase)
        $synth.Dispose()
    } catch {}
}
