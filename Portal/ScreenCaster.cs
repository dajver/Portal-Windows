//
//  ScreenCaster.cs
//  Portal
//
//  Casts an Android device screen to a window on the PC by driving
//  scrcpy (which handles capture, H.264 decoding and low-latency
//  rendering, plus touch/keyboard control back to the device).
//

using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

namespace Portal;

public sealed record AndroidDevice(string Serial, string Model)
{
    public string Label => string.IsNullOrEmpty(Model) ? Serial : $"{Model} ({Serial})";
}

public sealed class ScreenCaster : INotifyPropertyChanged
{
    public enum CastStatus { Idle, Casting, Error }

    public event PropertyChangedEventHandler? PropertyChanged;

    private List<AndroidDevice> _devices = [];
    private string? _selectedSerial;
    private CastStatus _status = CastStatus.Idle;
    private string _errorMessage = "";
    private bool _stayAwake = true;
    private bool _turnScreenOff;
    private bool _fullscreen;

    private readonly string? _scrcpyPath;
    private readonly string? _adbPath;
    private readonly string? _bundledServerPath;
    private Process? _scrcpy;

    // adb leaves a background server running after `adb devices`/scrcpy. Portal
    // stops it on exit, unless it was already running before Portal started
    // (another tool, e.g. Android Studio, may be using it).
    private readonly bool _adbServerWasRunning = Process.GetProcessesByName("adb").Length > 0;

    public string ToolStatus { get; }

    public ScreenCaster()
    {
        // Prefer the copies bundled next to the app (self-contained builds) so a
        // clean PC works; fall back to system installs for dev builds. The scrcpy
        // Windows release ships adb.exe and scrcpy-server in the same folder.
        var toolsDir = Path.Combine(AppContext.BaseDirectory, "tools");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME");
        var androidSdkRoot = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");

        _adbPath = Locate("adb.exe", [
            Path.Combine(toolsDir, "adb.exe"),
            Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe"),
            androidHome is null ? "" : Path.Combine(androidHome, "platform-tools", "adb.exe"),
            androidSdkRoot is null ? "" : Path.Combine(androidSdkRoot, "platform-tools", "adb.exe"),
        ]);
        _scrcpyPath = Locate("scrcpy.exe", [
            Path.Combine(toolsDir, "scrcpy.exe"),
            Path.Combine(localAppData, @"Microsoft\WinGet\Links\scrcpy.exe"),
            Path.Combine(home, @"scoop\shims\scrcpy.exe"),
            @"C:\ProgramData\chocolatey\bin\scrcpy.exe",
            @"C:\Program Files\scrcpy\scrcpy.exe",
        ]);

        // Bundled scrcpy finds scrcpy-server beside its exe, but be explicit so a
        // PATH-shadowed copy can never pair with a mismatched server.
        if (_scrcpyPath is not null &&
            Path.GetDirectoryName(_scrcpyPath) is string scrcpyDir &&
            File.Exists(Path.Combine(scrcpyDir, "scrcpy-server")))
        {
            _bundledServerPath = Path.Combine(scrcpyDir, "scrcpy-server");
        }

        var missing = new List<string>();
        if (_scrcpyPath is null) missing.Add("scrcpy (run scripts\\fetch_tools.ps1 or `winget install scrcpy`)");
        if (_adbPath is null) missing.Add("adb (Android platform-tools)");
        if (missing.Count == 0)
        {
            ToolStatus = "Ready";
        }
        else
        {
            ToolStatus = "Missing: " + string.Join(", ", missing);
            _errorMessage = "Missing required tools: " + string.Join(", ", missing);
            _status = CastStatus.Error;
        }
    }

    // MARK: Published state

    public List<AndroidDevice> Devices
    {
        get => _devices;
        private set { _devices = value; OnChanged(); }
    }

    public string? SelectedSerial
    {
        get => _selectedSerial;
        set { _selectedSerial = value; OnChanged(); OnChanged(nameof(CanCast)); }
    }

    public CastStatus Status
    {
        get => _status;
        private set
        {
            _status = value;
            OnChanged();
            OnChanged(nameof(IsCasting));
            OnChanged(nameof(IsNotCasting));
            OnChanged(nameof(StatusText));
        }
    }

    public bool StayAwake { get => _stayAwake; set { _stayAwake = value; OnChanged(); } }
    public bool TurnScreenOff { get => _turnScreenOff; set { _turnScreenOff = value; OnChanged(); } }
    public bool Fullscreen { get => _fullscreen; set { _fullscreen = value; OnChanged(); } }

    public bool ToolsAvailable => _scrcpyPath is not null && _adbPath is not null;
    public bool IsCasting => _status == CastStatus.Casting;
    public bool IsNotCasting => !IsCasting;
    public bool CanCast => ToolsAvailable && _selectedSerial is not null;

    public string StatusText => _status switch
    {
        CastStatus.Casting => "Casting — the mirror window is open.",
        CastStatus.Error => _errorMessage,
        _ when !ToolsAvailable => ToolStatus,
        _ when _devices.Count == 0 => "Connect a device with USB debugging on, then Refresh.",
        _ => "Press Cast to open the mirror window.",
    };

    // MARK: Device discovery

    public async Task RefreshDevicesAsync()
    {
        if (_adbPath is null) return;
        var output = await Task.Run(() => RunCapturing(_adbPath, ["devices", "-l"])) ?? "";

        var found = new List<AndroidDevice>();
        foreach (var line in output.Split('\n').Skip(1))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2 || parts[1] != "device") continue;
            var serial = parts[0];
            var model = parts.FirstOrDefault(p => p.StartsWith("model:"))?
                ["model:".Length..].Replace('_', ' ') ?? "";
            found.Add(new AndroidDevice(serial, model));
        }
        Devices = found;
        if (_selectedSerial is null || !found.Any(d => d.Serial == _selectedSerial))
        {
            SelectedSerial = found.FirstOrDefault()?.Serial;
        }
        OnChanged(nameof(StatusText));
    }

    // MARK: Casting lifecycle

    public void Start()
    {
        if (_scrcpyPath is null || _selectedSerial is not string serial || _scrcpy is not null) return;
        var device = _devices.FirstOrDefault(d => d.Serial == serial);
        var title = device is null ? "Portal" : $"Portal — {device.Label}";

        var psi = new ProcessStartInfo(_scrcpyPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true, // scrcpy opens its own mirror window; hide the console
        };
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add(serial);
        psi.ArgumentList.Add("--window-title");
        psi.ArgumentList.Add(title);
        if (_stayAwake) psi.ArgumentList.Add("--stay-awake");
        if (_turnScreenOff) psi.ArgumentList.Add("--turn-screen-off");
        if (_fullscreen) psi.ArgumentList.Add("--fullscreen");

        // Ensure scrcpy uses the same adb (and server) we found, not whatever is on PATH.
        if (_adbPath is not null) psi.Environment["ADB"] = _adbPath;
        if (_bundledServerPath is not null) psi.Environment["SCRCPY_SERVER_PATH"] = _bundledServerPath;

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        // scrcpy exiting (window closed, or device unplugged) returns us to idle.
        proc.Exited += (_, _) => System.Windows.Application.Current?.Dispatcher.Invoke(() =>
        {
            _scrcpy = null;
            if (_status == CastStatus.Casting) Status = CastStatus.Idle;
        });

        try
        {
            proc.Start();
            _scrcpy = proc;
            Status = CastStatus.Casting;
        }
        catch (Exception ex)
        {
            _errorMessage = $"Failed to launch scrcpy: {ex.Message}";
            Status = CastStatus.Error;
        }
    }

    public void Stop()
    {
        if (_scrcpy is not Process proc) return;
        proc.EnableRaisingEvents = false;
        try
        {
            if (!proc.HasExited && !proc.CloseMainWindow())
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException) { /* already exited */ }
        _scrcpy = null;
        if (_status == CastStatus.Casting) Status = CastStatus.Idle;
    }

    public void Toggle()
    {
        if (IsCasting) Stop(); else Start();
    }

    /// App exit: stop casting and shut down the adb server Portal started.
    public void Shutdown()
    {
        Stop();
        if (_adbPath is null || _adbServerWasRunning) return;
        try
        {
            var psi = new ProcessStartInfo(_adbPath) { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("kill-server");
            using var proc = Process.Start(psi);
            proc?.WaitForExit(3000);
        }
        catch { /* exiting anyway */ }
    }

    // MARK: Helpers

    internal static string? Locate(string name, string[] candidates)
    {
        foreach (var path in candidates)
        {
            if (path.Length > 0 && File.Exists(path)) return path;
        }
        // Fall back to a PATH search, like `where.exe` would do.
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), name);
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { /* malformed PATH entry */ }
        }
        return null;
    }

    private static string? RunCapturing(string fileName, string[] args)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            return output;
        }
        catch
        {
            return null;
        }
    }

    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
