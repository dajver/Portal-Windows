# CLAUDE.md

Guidance for working in this repo. Keep it current when architecture changes.

## What this is

Portal is a native Windows (WPF, .NET 8) app that mirrors an Android screen in
a window. It is a **front-end that drives `scrcpy` + `adb`** as subprocesses —
it does not decode video itself. It is the Windows port of the macOS Portal app
at `~/ios/portal` (SwiftUI); keep behavior and UI in sync when practical.

## Architecture

- `Portal/ScreenCaster.cs` — the engine. Locates tools, lists devices
  (`adb devices -l`), and launches/stops `scrcpy` for the selected serial.
  `INotifyPropertyChanged`; UI binds straight to it.
- `Portal/MainWindow.xaml(.cs)` — UI: device picker, Cast/Stop, option toggles.
- `Portal/App.xaml` — shared styles (prominent button, brushes).
- `scripts/fetch_tools.ps1` — downloads the latest scrcpy win64 release
  (includes `adb.exe` + `scrcpy-server`) into `tools/`.
- `scripts/publish.ps1` — self-contained publish → copies `tools/` → `dist/Portal`.

Tool lookup prefers `tools\` next to the exe (self-contained builds), then
winget/scoop/chocolatey/Program Files, the Android SDK (`%LOCALAPPDATA%\Android\Sdk`,
`ANDROID_HOME`, `ANDROID_SDK_ROOT`), then `PATH`. scrcpy is pointed at the
sibling server via `SCRCPY_SERVER_PATH` and adb via the `ADB` env var.

## Build & run

```powershell
dotnet build Portal\Portal.csproj      # works on macOS/Linux too (EnableWindowsTargeting)
dotnet run --project Portal\Portal.csproj   # Windows only
```

Testing a cast needs a real Android device with USB debugging (emulators throw
a virtual-encoder error).

## Non-obvious gotchas

- **Do not reintroduce an ffmpeg pipeline.** The Mac version once piped
  `adb screenrecord | ffmpeg`; it hangs on a static screen. scrcpy is the
  correct approach.
- **The project cross-compiles from macOS** (`EnableWindowsTargeting=true` in
  the csproj) — `dotnet build`/`publish` verify it, but it can only *run* on
  Windows.
- `CreateNoWindow = true` when launching scrcpy — otherwise a console window
  pops up alongside the mirror window.
- `Stop()` tries `CloseMainWindow()` first (graceful, lets scrcpy restore the
  device screen state) and falls back to `Kill(entireProcessTree: true)`.
- `Assets/Portal.ico` is generated from the Mac app's icon PNGs (PNG-compressed
  ICO entries); regenerate from `~/ios/portal/.../AppIcon.appiconset` if the
  icon changes.
- scrcpy's Windows release zip already contains `adb.exe` and `scrcpy-server`,
  so `tools/` is one flat folder — no dylib/signing dance like on macOS.
- **Save `scripts/*.ps1` as UTF-8 *with* BOM if they contain any non-ASCII
  character.** Windows PowerShell 5.1 decodes BOM-less files as Windows-1252, so
  an em-dash (`E2 80 94`) becomes `â€”` — and that trailing U+201D is a curly
  quote, which the PS parser accepts as a real string delimiter. The script then
  dies with a bogus "string is missing the terminator". It parses fine under
  pwsh/macOS, so this only shows up on the target platform.
- The published `Portal.exe` is **unsigned**, so a first run on another machine
  can trip SmartScreen ("Windows protected your PC"). That is an
  unrecognized-publisher prompt, not a detection. Build from source rather than
  passing prebuilt binaries around.
