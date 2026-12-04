//
//  AirPlayReceiver.cs
//  Portal
//
//  Mirrors an iPhone/iPad screen by running UxPlay, an AirPlay receiver, as a
//  subprocess (Windows has no USB screen-capture path for iOS like the Mac).
//  While it runs, the PC shows up as "Portal" under Screen Mirroring in the
//  device's Control Center; UxPlay opens the mirror window when it connects.
//  View-only.
//
//  Over USB: with Personal Hotspot on and the device plugged in, Apple's driver
//  (from the Apple Devices app / iTunes) adds an "Apple Mobile Device Ethernet"
//  network adapter. AirPlay then runs over that cable link instead of Wi-Fi —
//  the same receiver, just a different network path.
//

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace Portal;

public sealed class AirPlayReceiver : INotifyPropertyChanged
{
    /// The name the PC advertises to iOS devices.
    public const string ServerName = "Portal";

    public event PropertyChangedEventHandler? PropertyChanged;

    private readonly string? _uxplayPath;
    private Process? _uxplay;
    private Action? _closeLog;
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

    /// UxPlay's console output, kept for diagnosing a receiver that fails or is never seen.
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Portal", "uxplay.log");

    // MARK: USB (Personal Hotspot over the cable)

    private const string FirewallRuleName = "Portal AirPlay receiver (UxPlay)";

    /// The PC's IPv4 address on the iPhone/iPad USB tether, or null when no device
    /// is plugged in with Personal Hotspot on (or Apple's USB driver is missing).
    public static string? UsbTetherAddress()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (!nic.Description.Contains("Apple Mobile Device Ethernet", StringComparison.OrdinalIgnoreCase)) continue;
                var ip = nic.GetIPProperties().UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (ip is not null) return ip.Address.ToString();
            }
        }
        catch (NetworkInformationException) { }
        return null;
    }

    /// Whether an inbound allow rule exists for this uxplay.exe on every profile.
    /// The USB tether network is usually classed Public, which the default
    /// first-run firewall prompt (Private only) does not cover.
    private bool FirewallRuleExists()
    {
        var output = Run("netsh", $"advfirewall firewall show rule name=\"{FirewallRuleName}\" verbose");
        return output is not null && _uxplayPath is not null &&
               output.Contains(_uxplayPath, StringComparison.OrdinalIgnoreCase);
    }

    /// Adds (or re-points) the firewall rule. Shows a UAC prompt; false if declined.
    private bool AddFirewallRule()
    {
        var cmd =
            $"netsh advfirewall firewall delete rule name=\"{FirewallRuleName}\" >nul & " +
            $"netsh advfirewall firewall add rule name=\"{FirewallRuleName}\" dir=in action=allow " +
            $"program=\"{_uxplayPath}\" enable=yes profile=any";
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("cmd.exe", $"/c {cmd}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            proc?.WaitForExit();
            return proc?.ExitCode == 0;
        }
        catch (Win32Exception) { return false; } // UAC declined
    }

    // MARK: Lifecycle

    public void Start(bool fullscreen, bool viaUsb = false)
    {
        if (_uxplayPath is null || _uxplay is not null) return;

        string? warning = null;
        if (viaUsb && !FirewallRuleExists() && !AddFirewallRule())
        {
            warning = "Windows Firewall was not updated, so the device may not see “Portal” over USB.";
        }

        var psi = new ProcessStartInfo(_uxplayPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true, // UxPlay opens its own mirror window; hide the console
            RedirectStandardOutput = true,
            RedirectStandardError = true,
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

        // Tee UxPlay's output to a log; remember the last line for error messages.
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        StreamWriter log;
        try { log = new StreamWriter(LogPath, append: false) { AutoFlush = true }; }
        catch (IOException) { log = StreamWriter.Null; }
        var logLock = new object();
        _closeLog = () => { lock (logLock) log.Dispose(); };
        string? lastLine = null;
        DataReceivedEventHandler onLine = (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (logLock)
            {
                lastLine = e.Data.Trim();
                try { log.WriteLine(e.Data); } catch (ObjectDisposedException) { }
            }
        };
        proc.OutputDataReceived += onLine;
        proc.ErrorDataReceived += onLine;

        // UxPlay runs until we stop it, so exiting by itself is always a failure
        // (missing DLL, ports in use, ...).
        proc.Exited += (_, _) =>
        {
            proc.WaitForExit(); // drain the output readers
            string? detail;
            lock (logLock) { detail = lastLine; log.Dispose(); }
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                if (!ReferenceEquals(_uxplay, proc)) return;
                _uxplay = null;
                _error = $"The AirPlay receiver stopped unexpectedly (exit code {proc.ExitCode})" +
                         (detail is null ? "." : $": {detail}") + $" Log: {LogPath}";
                OnStateChanged();
            });
        };

        try
        {
            _error = warning;
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            _uxplay = proc;
        }
        catch (Exception ex)
        {
            log.Dispose();
            _error = $"Failed to launch UxPlay: {ex.Message}";
        }
        OnStateChanged();
    }

    private static string? Run(string fileName, string arguments)
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(fileName, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
            });
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            return proc.ExitCode == 0 ? output : null;
        }
        catch { return null; }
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
        _closeLog?.Invoke();
        _closeLog = null;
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
