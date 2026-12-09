# NightDimmer

A lightweight Windows 11 system tray utility that lets you dim your screen **below your laptop's minimum hardware brightness (`0%`)** for comfortable late-night studying — with a Windows 11 Quick Settings-style flyout, on-screen display (OSD) pill, and zero external dependencies.

## Features

- **Sub-zero dimming (down to `-85%`):** Multi-monitor, per-monitor DPI-aware, click-through overlay (`WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE`) that darkens every display without blocking mouse clicks or stealing focus. Capped at `85%` so your screen never becomes completely unreadable.
- **Unified dual-zone slider (`-85%` to `100%`):**
  - **`0%` to `100%` (Blue):** Controls your laptop's real hardware backlight via WMI (`WmiMonitorBrightnessMethods`).
  - **`-85%` to `0%` (Violet):** Keeps hardware backlight at `0%` and smoothly layers extra software dimming on top.
  - Falls back automatically to software-only dimming (`-85%` to `0%`) on external monitors that don't expose WMI brightness.
- **Sync with Windows Quick Settings (`0%` trigger):** When **Auto-dim when Windows brightness hits 0%** is enabled, dragging Windows' built-in Quick Settings brightness slider down to `0%` automatically engages night dimming, and raising it back above `0%` turns extra dimming off.
- **Laptop brightness key support past `0%`:**
  - Listens for **HID Consumer Control** brightness keys (`0x006F` / `0x0070` via Raw Input `HidP_GetUsages`) and **ASUS WMI hotkeys** (`AsusAtkWmiEvent` with automatic key-code learning).
  - Pressing **Brightness Down** past `0%` steps extra dimming deeper in `15%` increments; **Brightness Up** steps back toward `0%` before raising hardware brightness.
- **Quick presets & Windows 11 OSD:**
  - One-click presets in the flyout: **Normal**, **Study -25%**, **Night -50%**, **Deep -75%**.
  - Floating bottom-center OSD pill when using keyboard shortcuts.
- **Global shortcuts:**
  - `Ctrl + Alt + Down` — Step brightness down cleanly in `10%` increments past `0%` down to `-85%`
  - `Ctrl + Alt + Up` — Step brightness up cleanly through `0%` back to `100%`
  - `Ctrl + Alt + N` — Toggle Night Dim on/off
  - `Ctrl + Alt + 0` — Reset extra dimming to `0%`
- **Optional Windows startup:** Toggle **Start automatically with Windows** inside the flyout (`HKCU\...\Run`, no admin privileges required).

## Requirements

- Windows 10 / Windows 11 (`.NET Framework 4.8` and `csc.exe`, both built into Windows)
- No Visual Studio, .NET SDK, or NuGet packages required

## Download & Run

1. Download **`NightDimmer.exe`** from the [Releases](https://github.com/Vermadeepakd1/vibecodedtools/releases) page.
2. Double-click `NightDimmer.exe` to start it.
3. *(Optional)* In the bottom-right Windows taskbar tray, click the `^` overflow arrow and drag the **gold crescent moon** icon onto your taskbar next to the Quick Settings (Wi-Fi / Volume / Battery) icon for one-click access.
4. *(Optional)* Toggle **Start automatically with Windows** inside the flyout.

## Build from Source

```powershell
cd NightDimmer
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\NightDimmer.exe
```

## Project Files

| File | Purpose |
| --- | --- |
| `Program.cs` | Single-instance entry point, tray icon, unified level state, and hotkeys |
| `FlyoutWindow.cs` | Windows 11-style dark flyout with dual-zone slider, presets, and toggles |
| `OsdWindow.cs` | Bottom-center floating brightness/night-dim OSD pill |
| `OverlayManager.cs` | Per-monitor click-through dimming overlays and Z-order protection |
| `BrightnessController.cs` | Async WMI hardware brightness control, event watcher, and ASUS WMI key learning |
| `HidBrightnessListener.cs` | Raw Input HID Consumer Control listener (`0x006F` / `0x0070`) |
| `HotkeyManager.cs` | Global `Ctrl + Alt + ...` shortcut registration |
| `SettingsManager.cs` | `%APPDATA%\NightDimmer\settings.json` persistence and HKCU startup toggle |
| `build.ps1` | Compiles `NightDimmer.exe` using the built-in .NET Framework 4.8 `csc.exe` |
