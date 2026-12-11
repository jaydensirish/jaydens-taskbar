# Jayden's Taskbar

A liquid-glass taskbar for Windows 11 that replaces the Windows one: a floating glass pill with live refraction,
springy animations, your pinned apps, a Spotify song pill and its own settings.

**Ctrl+Alt+T** turns it on and off. When it is off, the Windows taskbar comes back.

## Features

- Glass: Liquid (refraction) or Frosted, tint follows Windows light/dark mode, accent colors, color or glass-tinted icons
- Motion: pour-in and drain on the hotkey, jelly bounce, dock-style magnify, click ripples, light that follows the mouse, edge glow to the music
- Bar: glass Start button, Search, Task View, pinned apps (copied from your Windows pins on first run), open windows, attention glow, progress bars
- Right side: tray icon drawer, quick settings, notifications, Spotify song with hover controls and a seek line, clock with a glass calendar, settings gear
- Right-click the bar: settings, Task Manager, restart, quit
- Hides in fullscreen apps (optional), starts with Windows (optional)

## Build

Needs the [.NET 11 SDK](https://dotnet.microsoft.com/download).

```powershell
.\build.ps1
```

This publishes to `.\app` and starts the taskbar. `.\build.ps1 -NoStart` only builds.

## Safety net

- If the taskbar crashes, a small guard process brings the Windows taskbar back.
- To force the Windows taskbar back: `app\JaydensTaskbar.exe --restore` (Win+R works when no taskbar is visible).
- `app\JaydensTaskbar.exe --quit` closes it.

## Smart App Control

Builds are not code-signed yet, so Windows 11 Smart App Control blocks them. Run it with Smart App Control off,
or wait for signed releases.

## Credits

- [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache-2.0) for the window list, tray and taskbar handling
- [NAudio](https://github.com/naudio/NAudio) (MIT) for the music level and volume

## License

MIT
