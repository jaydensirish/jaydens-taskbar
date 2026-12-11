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

## Install

Download `JaydensTaskbar.exe` from [Releases](../../releases), put it in a folder of its own and run it.
It needs the [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0).

**What it changes on your system** (a notice says so on first start):

- It hides the Windows taskbar while it runs (sets it to auto-hide) and puts it back when you turn it off or quit.
- It adds itself to the apps that start with Windows (HKCU `Run` key). Turn this off in its settings (the gear).
- It saves `settings.json`, `log.txt` and a `pins` folder next to the exe. Nothing else is written.

## Uninstall

1. Run `JaydensTaskbar.exe --uninstall`. It closes the taskbar, brings the Windows taskbar back and removes the startup entry.
2. Delete the folder.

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

Releases are not code-signed yet, so Windows 11 Smart App Control blocks them. Signing is being set up (below).

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

- Committers and reviewers: [jaydensirish](https://github.com/jaydensirish)
- Approvers: [jaydensirish](https://github.com/jaydensirish)

Every release is built from this repository by [GitHub Actions](.github/workflows/build.yml) and each signing request is approved by hand.

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

It reads the song Spotify is playing through Windows' own media controls, on your PC only.

## Credits

- [ManagedShell](https://github.com/cairoshell/ManagedShell) (Apache-2.0) for the window list, tray and taskbar handling
- [NAudio](https://github.com/naudio/NAudio) (MIT) for the music level and volume

## License

MIT
