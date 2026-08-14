# Portal (Windows)

Cast your Android device's screen to a window on your PC.

Portal is a small native Windows (WPF) app that mirrors an Android phone or
tablet in a window — with touch and keyboard control back to the device. It's a
friendly front-end around [`scrcpy`](https://github.com/Genymobile/scrcpy) and
`adb`, and packaged builds bundle those tools next to the app so it runs on a
clean PC with **no Android SDK and no setup**. It is the Windows counterpart of
the macOS Portal app.

## Features

- **One-click mirroring** — pick a connected device and press **Cast**.
- **Full control** — tap, swipe, type, and use the phone from your PC (via scrcpy).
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

## Build & run

```powershell
dotnet build Portal\Portal.csproj
dotnet run --project Portal\Portal.csproj
```

## Package

```powershell
powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Produces `dist\Portal\Portal.exe` — a self-contained folder (bundled .NET
runtime + tools) you can zip and hand to anyone.
