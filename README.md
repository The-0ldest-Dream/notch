# Boring Notch for Windows

A native Windows port of [Boring Notch](https://github.com/TheBoredTeam/boring.notch) - the app that turns the
MacBook notch into a dynamic-island style music controller, shelf and HUD.

The original is a macOS-only SwiftUI/AppKit app (it uses Apple's private media APIs, EventKit, AVFoundation,
XPC, etc.), so it cannot be compiled for Windows. This is a from-scratch port in **C# / WPF (.NET 8)** that
recreates the look and behaviour on Windows: a black pill pinned to the top-centre of your screen that
expands when you hover it.

## Requirements

* Windows 10 (1809+) or Windows 11
* To build: the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
  (the finished `BoringNotch.exe` needs nothing installed)

## Build & run

```bat
cd BoringNotch.Windows
build.bat          :: produces dist\BoringNotch.exe  (single file, self-contained)
run.bat            :: or run straight from source
```

No SDK on this machine? Push the repo to GitHub - `.github/workflows/build-windows.yml` builds the exe on
every push and attaches it to the run as the **BoringNotch-win-x64** artifact. Or open
`BoringNotch.Windows/BoringNotch.csproj` in Visual Studio 2022 and press F5.

## What it does

| Feature (macOS original)               | Windows version |
|----------------------------------------|-----------------|
| Notch that opens on hover              | Pill at top-centre; hover (configurable delay) or click to open, mouse-wheel gestures to open/close |
| Now playing + controls                 | Any app that registers with Windows media controls: Spotify, Apple Music, YouTube Music/any site in Chrome/Edge/Firefox, VLC... Play/pause, next/previous, seek, shuffle/repeat, album art, artwork-tinted colours, lighting glow |
| Live activity (art + visualizer)       | Same, shown in the closed notch while playing |
| Sneak peek (song title on change)      | Yes |
| Battery indicator + plug/unplug popup  | Yes (laptops) |
| Volume HUD replacement                 | Volume pop-up inside the notch (Windows' own flyout can't be suppressed, so both appear) |
| Shelf (drop files, drag them out)      | Yes: drop on the notch, drag out, click to open, right-click menu. Items reference the originals |
| Hide in fullscreen                     | Yes: always / only while media plays / never |
| Hide from screen recording             | Yes |
| Launch at login, tray icon, settings   | Yes (tray icon -> Settings / Quit) |
| Calendar                               | Week strip + button to open your calendar app |

### Not ported (no Windows equivalent, or too macOS-specific)

* Mirror (camera preview), brightness HUD, lyrics, AirDrop / Quick Share, Safari download indicator
* Calendar event & reminder sync (EventKit)
* Lock-screen widgets, hardware-notch sizing, Sparkle auto-updater, onboarding flow

## Notes

* Settings live in `%APPDATA%\BoringNotch\settings.json`, the shelf in `shelf.json`, errors in `log.txt`.
* The notch window never takes focus and everything outside the pill is click-through.
* It is placed on the primary display. Corner radii/animation follow the original `NotchShape`.

## Project layout

```
BoringNotch.Windows/
  App.xaml(.cs)           startup, single-instance, tray icon
  AppSettings.cs          settings (same names/defaults as the macOS Defaults keys)
  Services/               MediaService (GSMTC), BatteryService, VolumeService (Core Audio),
                          FullscreenDetector, ShelfService, StartupService
  Views/                  NotchWindow, NotchBackground (NotchShape), HomeView, ShelfView,
                          CalendarView, VisualizerControl, SettingsWindow
  Native/NativeMethods.cs Win32 P/Invokes
```

## License

GPL-3.0, same as the original project (see `LICENSE`).
