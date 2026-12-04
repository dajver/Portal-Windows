# Portal (Windows)

Cast your Android or iOS device's screen to a window on your PC.

Portal is a small native Windows (WPF) app that mirrors an Android phone or
tablet in a window — with touch and keyboard control back to the device. It's a
friendly front-end around [`scrcpy`](https://github.com/Genymobile/scrcpy) and
`adb`, and packaged builds bundle those tools next to the app so it runs on a
clean PC with **no Android SDK and no setup**. It is the Windows counterpart of
the macOS Portal app.

## Features

- **One-click mirroring** — pick a connected device and press **Cast**.
- **Full control** — tap, swipe, type, and use the phone from your PC (via scrcpy).
- **iPhone & iPad mirroring** — Portal runs an AirPlay receiver from the moment
  it opens: just pick "Portal" under Screen Mirroring on the device (view-only,
  over Wi‑Fi or USB, via [UxPlay](https://github.com/FDH2/UxPlay)).
- **Live device list** — detects everything `adb` sees; refreshes on demand.
- **Options** — keep the device awake, turn the device screen off while casting,
  or open the mirror in fullscreen.
- **Self-contained** — packaged builds embed the .NET runtime plus `adb`,
  `scrcpy`, and `scrcpy-server`; recipients don't install anything.

## Requirements

**To use a packaged build**
- Windows 10/11 (x64).
- An Android device with **USB debugging** enabled (Settings → Developer options),
  connected over USB or `adb` Wi‑Fi. Approve the "Allow USB debugging?" prompt on
  the device the first time.
- Or an iPhone/iPad on the **same Wi‑Fi network** as the PC. The first time,
  allow `uxplay.exe` through Windows Firewall when prompted; the network must be
  set to **Private**, not Public, for the device to see the PC.

**To build from source (on Windows)**
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
- scrcpy + adb for dev runs — either `winget install scrcpy` (includes adb), or:
  ```powershell
  powershell -ExecutionPolicy Bypass -File scripts\fetch_tools.ps1
  ```
  which downloads the latest scrcpy Windows release (adb included) into `tools\`.
  Copy `tools\` next to the built `Portal.exe`, or rely on system installs —
  the app checks `tools\` first, then winget/scoop/chocolatey/Program Files
  locations, the Android SDK, and `PATH`.

## How it works

```
Portal (WPF)  ──launches──►  scrcpy.exe  ──USB/adb──►  Android device
                                │
                                └─ mirror window (video + input)
```

Portal locates the tools (preferring copies bundled in `tools\` next to the
exe, then system installs), lists devices with `adb devices -l`, and launches
`scrcpy` for the selected serial with the chosen options. scrcpy does all the
heavy lifting: capture, H.264 decode, low-latency rendering, and input.

iOS devices take a different path. Windows cannot capture an iPhone over USB
the way the Mac app does, so Portal launches UxPlay, an AirPlay receiver. While
it runs, the PC appears as "Portal" in the device's Control Center → Screen
Mirroring, and UxPlay opens the mirror window when the device connects. See
`Portal/AirPlayReceiver.cs`.

## Build & run

```powershell
dotnet build Portal\Portal.csproj
dotnet run --project Portal\Portal.csproj
```

### iOS mirroring (UxPlay)

UxPlay publishes no Windows binaries, so it is built from source once:

```powershell
winget install MSYS2.MSYS2
powershell -ExecutionPolicy Bypass -File scripts\build_uxplay.ps1
```

This compiles UxPlay in MSYS2 and stages it, with the GStreamer runtime it
needs, into `tools\uxplay` (a few hundred MB; not committed). Without it the
app still works for Android and tells you iOS mirroring is unavailable.

## Package

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Produces `dist\Portal\Portal.exe` — a self-contained folder (bundled .NET
runtime + tools) you can zip and hand to anyone.
If `tools\uxplay` has been built it is bundled too. UxPlay is GPL‑3.0 and the
GStreamer/FFmpeg DLLs beside it are mostly LGPL; `tools\uxplay\NOTICE.txt`
records the exact source commit — keep it in anything you redistribute.

## Notes & limitations

- **iOS over USB** works by running AirPlay over the cable: install the
  "Apple Devices" app (for Apple's USB driver), plug in the iPhone/iPad, turn on
  Settings → Personal Hotspot, then pick "Portal" under Screen Mirroring.
  Personal Hotspot must be offered by your carrier plan. The first launch asks
  once for admin rights to allow the receiver through Windows Firewall.
- **iOS mirroring is view-only.** iOS offers no way to send
  input back, and DRM-protected video shows as black. If "Portal" does not
  appear on the device, it is almost always Windows Firewall or a Public
  network profile.
- After pressing **Stop Casting**, "Portal" can linger in the device's Screen
  Mirroring list for a short while before it disappears.
