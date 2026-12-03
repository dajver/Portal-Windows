//
//  AirPlayReceiver.cs
//  Portal
//
//  Mirrors an iPhone/iPad screen by running UxPlay, an AirPlay receiver, as a
//  subprocess (Windows has no USB screen-capture path for iOS like the Mac).
//  While it runs, the PC shows up as "Portal" under Screen Mirroring in the
//  device's Control Center; UxPlay opens the mirror window when it connects.
//  View-only, Wi-Fi only.
//

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

namespace Portal;

public sealed class AirPlayReceiver : INotifyPropertyChanged
{
    /// The name the PC advertises to iOS devices.
    public const string ServerName = "Portal";

    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly string? _uxplayPath;
    private Process? _uxplay;
    private bool _playAudio = true;
    private string? _error;

    public AirPlayReceiver()
    {
        // scripts\build_uxplay.ps1 produces tools\uxplay; MSYS2 is the dev fallback.
        _uxplayPath = ScreenCaster.Locate("uxplay.exe", [
            Path.Combine(AppContext.BaseDirectory, "tools", "uxplay", "bin", "uxplay.exe"),
            @"C:\msys64\ucrt64\bin\uxplay.exe",
            @"C:\msys64\clangarm64\bin\uxplay.exe",
            @"C:\msys64\mingw64\bin\uxplay.exe",
        ]);
    }

    public bool ToolAvailable => _uxplayPath is not null;
    public bool IsRunning => _uxplay is not null;
    public string? Error => _error;

    public bool PlayAudio { get => _playAudio; set { _playAudio = value; OnChanged(); } }

    public void Start(bool fullscreen)
    {
        if (_uxplayPath is null || _uxplay is not null) return;

        var psi = new ProcessStartInfo(_uxplayPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true, // UxPlay opens its own mirror window; hide the console
        };
        psi.ArgumentList.Add("-n");
        psi.ArgumentList.Add(ServerName);
        psi.ArgumentList.Add("-nh"); // advertise as "Portal", not "Portal@HOSTNAME"
        // Named explicitly: UxPlay's -fs and Alt+Enter toggle need the D3D11 sink.
        psi.ArgumentList.Add("-vs");
        psi.ArgumentList.Add("d3d11videosink");
        if (fullscreen) psi.ArgumentList.Add("-fs");
        if (!_playAudio)
        {
            psi.ArgumentList.Add("-as");
            psi.ArgumentList.Add("0");
        }

        // A bundled build is a relocated slice of MSYS2 (bin\, lib\gstreamer-1.0\).
        // Pin GStreamer to it so it never mixes with another install on the PC.
        var binDir = Path.GetDirectoryName(_uxplayPath)!;
        var root = Path.GetDirectoryName(binDir) ?? binDir;
        var plugins = Path.Combine(root, "lib", "gstreamer-1.0");
        if (Directory.Exists(plugins))
        {
            psi.Environment["PATH"] = binDir + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
            psi.Environment["GST_PLUGIN_SYSTEM_PATH_1_0"] = plugins;
            psi.Environment["GST_PLUGIN_PATH_1_0"] = "";
            var scanner = Path.Combine(root, "libexec", "gstreamer-1.0", "gst-plugin-scanner.exe");
            if (File.Exists(scanner)) psi.Environment["GST_PLUGIN_SCANNER_1_0"] = scanner;
            var cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Portal");
            Directory.CreateDirectory(cacheDir);
            psi.Environment["GST_REGISTRY_1_0"] = Path.Combine(cacheDir, "gstreamer-registry.bin");
        }

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        // UxPlay runs until we stop it, so exiting by itself is always a failure
        // (missing DLL, ports in use, ...).
        proc.Exited += (_, _) => System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            if (!ReferenceEquals(_uxplay, proc)) return;
            _uxplay = null;
            _error = $"The AirPlay receiver stopped unexpectedly (exit code {proc.ExitCode}).";
            OnStateChanged();
        });

        try
        {
            _error = null;
            proc.Start();
            _uxplay = proc;
        }
        catch (Exception ex)
        {
            _error = $"Failed to launch UxPlay: {ex.Message}";
        }
        OnStateChanged();
    }

    public void Stop()
    {
        if (_uxplay is not Process proc) return;
        proc.EnableRaisingEvents = false;
        _uxplay = null;
        try
        {
            // It is a console process with no main window to close while idle.
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { /* already exited */ }
        OnStateChanged();
    }

    private void OnStateChanged()
    {
        OnChanged(nameof(IsRunning));
        OnChanged(nameof(Error));
    }

    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
