# vibecodedtools

A collection of lightweight, dependency-free Windows desktop utilities.

## Tools

### [NightDimmer](./NightDimmer)
A Windows 11 system tray utility that dims your laptop screen **below the hardware minimum (`0%`)** for comfortable late-night studying.

- **Windows 11 Quick Settings-style flyout** with a dual-zone active-fill slider (`100%` hardware brightness down to `-85%` extra night dimming)
- **Quick presets** (`Normal`, `Study -25%`, `Night -50%`, `Deep -75%`) and bottom-center OSD pill
- **Windows Quick Settings sync:** optionally engages extra night dimming automatically when Windows brightness hits `0%`
- **Brightness key & hotkey support:** intercepts HID Consumer Control / ASUS WMI (`AsusAtkWmiEvent`) brightness keys past `0%`, plus global hotkeys (`Ctrl+Alt+Up/Down`, `Ctrl+Alt+N`, `Ctrl+Alt+0`)
- **Zero external dependencies:** compiles directly using Windows' built-in `.NET Framework 4.8` C# compiler (`csc.exe`)

#### Download & Run
Download the latest pre-built `NightDimmer.exe` from the [GitHub Releases](https://github.com/Vermadeepakd1/vibecodedtools/releases) page and run it directly — no installation or dependencies required.

#### Build from Source
```powershell
git clone https://github.com/Vermadeepakd1/vibecodedtools.git
cd vibecodedtools\NightDimmer
powershell -ExecutionPolicy Bypass -File .\build.ps1
.\NightDimmer.exe
```
