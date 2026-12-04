# CLAUDE.md

Guidance for working in this repo. Keep it current when architecture changes.

## What this is

Portal is a native Windows (WPF, .NET 8) app that mirrors an Android or iOS
screen in a window. It is a **front-end that drives subprocesses** — `scrcpy` +
`adb` for Android, `uxplay` (an AirPlay receiver) for iOS — and does not decode
video itself. It is the Windows port of the macOS Portal app
at `~/ios/portal` (SwiftUI); keep behavior and UI in sync when practical.

## Architecture

- `Portal/ScreenCaster.cs` — the Android engine. Locates tools, lists devices
  (`adb devices -l`), and launches/stops `scrcpy` for the selected serial.
  `INotifyPropertyChanged`.
- `Portal/AirPlayReceiver.cs` — the iOS engine. Launches/stops `uxplay.exe`,
  which advertises the PC as "Portal" over AirPlay and opens its own mirror
  window when an iPhone/iPad connects.
- `Portal/MainViewModel.cs` — what the window binds to: one device list over
  both engines (Android devices + a fixed AirPlay entry) and the combined state.
- `Portal/MainWindow.xaml(.cs)` — UI: device picker, Cast/Stop, option toggles.
- `Portal/App.xaml` — shared styles (prominent button, brushes).
- `scripts/fetch_tools.ps1` — downloads the latest scrcpy win64 release
  (includes `adb.exe` + `scrcpy-server`) into `tools/`.
- `scripts/build_uxplay.ps1` (+ `build_uxplay.sh`, run inside MSYS2) — compiles
  UxPlay from source and stages it with its GStreamer runtime into `tools/uxplay`
  (`bin\`, `lib\gstreamer-1.0\`, `libexec\`). Gitignored — hundreds of MB.
- `scripts/publish.ps1` — self-contained publish → copies `tools/` → `dist/Portal`.
- `packaging/README.txt` — end-user instructions copied into the package.
- `.github/workflows/build.yml` — builds the complete package (incl. UxPlay) on
  a Windows runner and uploads it as the `Portal-win64` artifact.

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
a virtual-encoder error). Testing iOS needs a Windows PC with `tools\uxplay`
built and an iPhone/iPad on the same Wi-Fi.

## Non-obvious gotchas

- **Do not reintroduce an ffmpeg pipeline.** The Mac version once piped
  `adb screenrecord | ffmpeg`; it hangs on a static screen. scrcpy is the
  correct approach.
- **The project cross-compiles from macOS** (`EnableWindowsTargeting=true` in
  the csproj) — `dotnet build`/`publish` verify it, but it can only *run* on
  Windows.
- `CreateNoWindow = true` when launching scrcpy — otherwise a console window
  pops up alongside the mirror window.
- On exit, `MainViewModel.Shutdown()` stops the receiver and runs
  `adb kill-server` — but only if no adb was running when Portal started (other
  tools such as Android Studio share that server). The receiver is started
  *before* the first adb query and never after shutdown: a cold adb server takes
  seconds, and a window closed meanwhile used to leave an orphaned uxplay.exe.
- `Stop()` tries `CloseMainWindow()` first (graceful, lets scrcpy restore the
  device screen state) and falls back to `Kill(entireProcessTree: true)`.
- `Assets/Portal.ico` is generated from the Mac app's icon PNGs (PNG-compressed
  ICO entries); regenerate from `~/ios/portal/.../AppIcon.appiconset` if the
  icon changes.
- scrcpy's Windows release zip already contains `adb.exe` and `scrcpy-server`,
  so `tools/` is one flat folder — no dylib/signing dance like on macOS.
- **iOS mirroring on Windows is AirPlay, not USB.** The Mac app captures the
  device over USB via AVFoundation; Windows has no equivalent, so Portal runs an
  AirPlay receiver and the user starts mirroring *from the device* (Control
  Center → Screen Mirroring → "Portal"). That is why the picker has a fixed
  "iPhone / iPad (AirPlay)" entry instead of discovered iOS devices, and why
  "casting" for iOS means "receiver running", not "a device is connected".
- **The AirPlay receiver is always on**: `MainViewModel` starts UxPlay when the
  app loads (and restarts it when audio/fullscreen change), so mirroring is just
  Control Center → Screen Mirroring on the device. One "iPhone / iPad" picker
  entry covers Wi-Fi and USB — UxPlay listens on every interface. Android casting
  runs independently alongside it (`CanChangeTarget` only locks during scrcpy).
- **"iOS over USB" is still AirPlay**, run over the Personal Hotspot USB tether:
  Apple's driver (Apple Devices app / iTunes) exposes an "Apple Mobile Device
  Ethernet" adapter, which `AirPlayReceiver.UsbTetherAddress()` detects. That
  network is usually classed Public, so the receiver's first start adds an
  inbound allow rule for uxplay.exe on all profiles (one UAC prompt) — which also
  makes Wi-Fi work on a Public network. Do not swap this for a raw
  USB capture hack (quicktime_video_hack + Zadig/WinUSB) — it replaces Apple's
  driver and breaks on new iOS releases.
- UxPlay's stdout/stderr go to `%LOCALAPPDATA%\Portal\uxplay.log`; the last
  line is shown if it exits unexpectedly.
- **UxPlay has no official Windows binary** — it must be built with MSYS2
  (`build_uxplay.ps1`). Do not swap in a community prebuilt. The default ref is
  `master` (1.74+) because it has a built-in mDNS responder; tags ≤ v1.73.x
  need Apple's Bonjour SDK to build and the Bonjour service at runtime.
- **The bundled UxPlay is a relocated slice of MSYS2.** `AirPlayReceiver` pins
  GStreamer to it via `GST_PLUGIN_SYSTEM_PATH_1_0` / `GST_PLUGIN_SCANNER_1_0` /
  `GST_REGISTRY_1_0` and prepends its `bin\` to `PATH`; without that, another
  GStreamer install on the PC can shadow its plugins.
- **UxPlay must be built with `-DNO_MARCH_NATIVE=ON`** (set in
  `build_uxplay.sh`). Its default `-march=native` made the GitHub Actions build
  crash with 0xC000001D (illegal instruction) ~10 s after start on an Intel
  i3-N305 — after the UI already showed "Ready", so short smoke tests miss it.
- UxPlay is passed `-vs d3d11videosink` explicitly: its `-fs` flag and Alt+Enter
  fullscreen toggle only work with the D3D11 sink, not `autovideosink`.
- `AirPlayReceiver.Stop()` kills the process outright — UxPlay is a console
  process with no main window while idle, so `CloseMainWindow()` does nothing
  (or only closes the video window and leaves the receiver running).
- `scripts/build_uxplay.sh` must keep **LF** line endings (`.gitattributes`
  enforces it); a CRLF checkout breaks it under MSYS2 bash.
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
