$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$outExe = Join-Path $PSScriptRoot "NightDimmer.exe"

$sources = @(
    (Join-Path $PSScriptRoot "Program.cs"),
    (Join-Path $PSScriptRoot "SettingsManager.cs"),
    (Join-Path $PSScriptRoot "BrightnessController.cs"),
    (Join-Path $PSScriptRoot "OverlayManager.cs"),
    (Join-Path $PSScriptRoot "HotkeyManager.cs"),
    (Join-Path $PSScriptRoot "HidBrightnessListener.cs"),
    (Join-Path $PSScriptRoot "FlyoutWindow.cs"),
    (Join-Path $PSScriptRoot "OsdWindow.cs")
)

& $csc `
    /nologo `
    /target:winexe `
    /optimize+ `
    /out:$outExe `
    "/reference:System.dll" `
    "/reference:System.Core.dll" `
    "/reference:System.Drawing.dll" `
    "/reference:System.Management.dll" `
    "/reference:System.Runtime.Serialization.dll" `
    "/reference:System.Windows.Forms.dll" `
    "/reference:System.Xaml.dll" `
    "/reference:$wpfDir\WindowsBase.dll" `
    "/reference:$wpfDir\PresentationCore.dll" `
    "/reference:$wpfDir\PresentationFramework.dll" `
    $sources

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Built $outExe successfully."
