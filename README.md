# RAM optimization

A lightweight, standalone Windows 11 system tray memory optimizer crafted with **macOS 27 Liquid Glass** visual design and zero third-party runtime dependencies.

<p align="center">
  <img src="docs/preview_popup_dark.png" width="320" alt="Dark Mode Popover" />
  <img src="docs/preview_popup_light.png" width="320" alt="Light Mode Popover" />
</p>

<p align="center">
  <img src="docs/preview_context_menu_dark.png" width="240" alt="Context Menu" />
  <img src="docs/preview_tray_icons.png" width="360" alt="Live Tray Icons" />
</p>

## Features

- **Fast Working-Set Cleanup Engine**: Inspired by Samsung Device Care's memory cleaner, iterates active processes, invokes `psapi.dll!EmptyWorkingSet`, and measures freed memory via `psapi.dll!GetProcessMemoryInfo` in $O(1)$ per process (~400–500 ms for ~150 processes).
- **Standard & Administrator Depth Modes**: Works out of the box under standard user privileges, with one-click UAC elevation (`SeDebugPrivilege`) for deeper system process cleanup.
- **macOS 27 Liquid Glass UI (GPU-Accelerated WPF)**:
  - Overscanned (`+48px`) real-desktop Gaussian blur (zero dark edge halo) + curved edge lens bevel + directional `135°` specular rim lighting + inverse-clipped floating drop shadow.
  - Real-time switching between **Auto / Light / Dark** appearance and **Clear / Regular / Tinted** Liquid Glass tiers.
  - Persistent settings stored in `%LocalAppData%\RAM optimization\settings.txt`.
- **2× Supersampled Live Tray Icon**: Displays real-time physical RAM percentage in the Windows taskbar notification area (automatically adapting to Light/Dark taskbar themes, with orange ≥70%, red ≥85%, and blue lightning while optimizing).
- **Ultra-Low Idle Footprint**: Releases desktop backdrop captures on hide and trims its own working set (~14 MB resident).
- **Auto-Optimize & Startup Toggle**: Optional automatic cleanup when memory usage reaches ≥85% (with 5-minute cooldown) and Windows startup registry integration (`HKCU\...\Run`).

## Usage

Download `RAM optimization.exe` from [Releases](../../releases) and run it directly (no installer required):

- **Left-click tray icon**: Open the Liquid Glass popover panel.
- **Double-click tray icon**: Optimize memory immediately with a completion notification.
- **Right-click tray icon**: Open the quick context menu.

## Build from Source

Requires only Windows with built-in **.NET Framework 4.x** (`csc.exe`, C# 5.0 — no .NET SDK needed):

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

> **Optional SF Pro Typography**: The UI uses `Noto Sans SC` / `Segoe UI Variable Display` / `Microsoft YaHei UI` by default. If you have Apple's `SF-Pro.ttf`, placing it at `assets\SF-Pro.ttf` next to the executable automatically enables `SF Pro + Noto Sans SC` composite DirectWrite rendering.

## CLI Diagnostics

- `--test-optimize`: Run a headless cleanup pass and print memory statistics to stdout.
- `--render-preview <dir>`: Render 2× Retina PNG previews of the popover, context menu, and tray icons.

## License

[MIT](LICENSE)
