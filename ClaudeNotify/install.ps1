param(
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$claudeDir = Join-Path $env:USERPROFILE ".claude"
$settingsPath = Join-Path $claudeDir "settings.json"
$targetNotifyPath = Join-Path $claudeDir "notify.ps1"
$sourceNotifyPath = Join-Path $PSScriptRoot "notify.ps1"
$protocolKey = "HKCU:\Software\Classes\claude-focus"

function New-HookEntry([string]$eventName, [string]$scriptPath) {
    $cmd = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$scriptPath`" -Event $eventName"
    return @(
        [PSCustomObject]@{
            matcher = ""
            hooks   = @(
                [PSCustomObject]@{
                    type    = "command"
                    command = $cmd
                }
            )
        }
    )
}

if ($Uninstall) {
    if (Test-Path $settingsPath) {
        $backup = "$settingsPath.backup-before-claudenotify-uninstall-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
        Copy-Item $settingsPath $backup -Force
        $cfg = Get-Content $settingsPath -Raw | ConvertFrom-Json
        if ($cfg.PSObject.Properties["hooks"] -and $cfg.hooks) {
            foreach ($hookKey in @("UserPromptSubmit", "Notification", "Stop", "PermissionRequest", "PostToolUseFailure")) {
                if ($cfg.hooks.PSObject.Properties[$hookKey]) {
                    $cfg.hooks.PSObject.Properties.Remove($hookKey)
                }
            }
            $cfg | ConvertTo-Json -Depth 12 | Set-Content $settingsPath -Encoding UTF8
        }
    }

    if (Test-Path $protocolKey) {
        Remove-Item $protocolKey -Recurse -Force
    }

    if (Test-Path $targetNotifyPath) {
        Remove-Item $targetNotifyPath -Force
    }

    Write-Host "ClaudeNotify hooks, protocol handler, and notify.ps1 removed."
    exit 0
}

if (-not (Test-Path $sourceNotifyPath)) {
    throw "Could not find $sourceNotifyPath"
}

New-Item -ItemType Directory -Force -Path $claudeDir | Out-Null
Copy-Item $sourceNotifyPath $targetNotifyPath -Force

# Merge hooks into ~/.claude/settings.json without clobbering existing settings
if (Test-Path $settingsPath) {
    $backup = "$settingsPath.backup-before-claudenotify-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    Copy-Item $settingsPath $backup -Force
    $raw = Get-Content $settingsPath -Raw
    $cfg = if ([string]::IsNullOrWhiteSpace($raw)) { [PSCustomObject]@{} } else { $raw | ConvertFrom-Json }
} else {
    $cfg = [PSCustomObject]@{}
}

if (-not $cfg.PSObject.Properties["hooks"] -or -not $cfg.hooks) {
    $cfg | Add-Member -NotePropertyName "hooks" -NotePropertyValue ([PSCustomObject]@{}) -Force
}

$hookMap = [ordered]@{
    "UserPromptSubmit"   = "Start"
    "Notification"       = "Notification"
    "Stop"               = "Stop"
    "PermissionRequest"  = "PermissionRequest"
    "PostToolUseFailure" = "ToolFailure"
}

foreach ($kv in $hookMap.GetEnumerator()) {
    $entry = New-HookEntry -eventName $kv.Value -scriptPath $targetNotifyPath
    $cfg.hooks | Add-Member -NotePropertyName $kv.Key -NotePropertyValue $entry -Force
}

$cfg | ConvertTo-Json -Depth 12 | Set-Content $settingsPath -Encoding UTF8

# Register claude-focus:// URL protocol so clicking Windows Toast notifications focuses your editor
New-Item -Path $protocolKey -Force | Out-Null
Set-ItemProperty -Path $protocolKey -Name "(Default)" -Value "URL:Claude Code Focus Protocol"
Set-ItemProperty -Path $protocolKey -Name "URL Protocol" -Value ""

$cmdKey = Join-Path $protocolKey "shell\open\command"
New-Item -Path $cmdKey -Force | Out-Null
$protocolCmd = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$targetNotifyPath`" -Event Focus -FocusUri `"%1`""
Set-ItemProperty -Path $cmdKey -Name "(Default)" -Value $protocolCmd

Write-Host "Installed ClaudeNotify to $targetNotifyPath"
Write-Host "Updated Claude Code hooks in $settingsPath"
Write-Host "Registered claude-focus:// click-to-focus protocol"
Write-Host "Test with: powershell -NoProfile -ExecutionPolicy Bypass -File `"$targetNotifyPath`" -Event Stop -ForceSound"
