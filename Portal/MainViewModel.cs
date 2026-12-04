//
//  MainViewModel.cs
//  Portal
//
//  What the window binds to: one device list over both engines — Android
//  devices (ScreenCaster / scrcpy) plus a fixed iPhone/iPad entry (AirPlayReceiver
//  / UxPlay) — and the combined cast state.
//
//  The AirPlay receiver starts with the app and keeps running, so mirroring an
//  iPhone only takes Control Center → Screen Mirroring → "Portal" on the device.
//  It listens on every network at once: Wi-Fi, or the USB cable when the device
//  has Personal Hotspot on. Android casting runs alongside it independently.
//

using System.ComponentModel;
using System.Net.NetworkInformation;

namespace Portal;

/// An entry in the device picker. <c>Device</c> is null for the iPhone/iPad entry.
public sealed record CastTarget(string Label, AndroidDevice? Device = null)
{
    public bool IsAirPlay => Device is null;
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private static readonly CastTarget IosTarget = new("iPhone / iPad");

    public event PropertyChangedEventHandler? PropertyChanged;

    public ScreenCaster Android { get; } = new();
    public AirPlayReceiver AirPlay { get; } = new();

    private List<CastTarget> _targets = [IosTarget];
    private CastTarget _selected = IosTarget;
    private bool _loaded;
    private bool _shutDown;
    private string? _usbAddress = AirPlayReceiver.UsbTetherAddress();

    public MainViewModel()
    {
        // Everything here is derived from the two engines; refresh all bindings.
        Android.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScreenCaster.Fullscreen)) RestartReceiver();
            RaiseAll();
        };
        AirPlay.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AirPlayReceiver.PlayAudio)) RestartReceiver();
            RaiseAll();
        };
        // The USB tether adapter appears/disappears as the cable or Personal Hotspot changes.
        NetworkChange.NetworkAddressChanged += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _usbAddress = AirPlayReceiver.UsbTetherAddress();
                RaiseAll();
            });
    }

    public List<CastTarget> Targets => _targets;

    public CastTarget? SelectedTarget
    {
        get => _selected;
        set
        {
            // The ComboBox pushes null while its item list is being swapped.
            if (value is null || value == _selected) return;
            _selected = value;
            if (value.Device is not null) Android.SelectedSerial = value.Device.Serial;
            RaiseAll();
        }
    }

    public bool IsAirPlaySelected => _selected.IsAirPlay;
    public bool IsAndroidSelected => !_selected.IsAirPlay;
    public bool IsUsbConnected => _usbAddress is not null;

    /// The picker and options stay usable while the AirPlay receiver idles in the background.
    public bool CanChangeTarget => !Android.IsCasting;

    /// "Casting" for the selected entry: scrcpy open, or the receiver running for iOS.
    public bool IsCasting => _selected.IsAirPlay ? AirPlay.IsRunning : Android.IsCasting;
    public bool IsNotCasting => !IsCasting;
    public bool CanCast => IsCasting || (_selected.IsAirPlay ? AirPlay.ToolAvailable : Android.CanCast);

    public ScreenCaster.CastStatus Status =>
        !_selected.IsAirPlay ? Android.Status
        : AirPlay.Error is not null ? ScreenCaster.CastStatus.Error
        : AirPlay.IsRunning ? ScreenCaster.CastStatus.Casting
        : ScreenCaster.CastStatus.Idle;

    public string StatusText
    {
        get
        {
            if (!_selected.IsAirPlay) return Android.StatusText;
            if (!AirPlay.ToolAvailable) return "iOS mirroring needs UxPlay — run scripts\\build_uxplay.ps1.";

            var warning = AirPlay.Error is string e ? e + " " : "";
            if (!AirPlay.IsRunning) return warning + "The receiver is off. Press Cast to turn it on.";

            var mirror = $"on the iPhone/iPad open Control Center → Screen Mirroring → “{AirPlayReceiver.ServerName}”.";
            return warning + (IsUsbConnected
                ? $"Ready over USB — {mirror}"
                : $"Ready — {mirror} (Same Wi‑Fi, or plug in by USB with Personal Hotspot on.)");
        }
    }

    public async Task RefreshDevicesAsync()
    {
        // Start the receiver with the app so the device only has to pick "Portal".
        // Before the adb query: a cold adb server takes seconds to come up.
        if (!_loaded) StartReceiver();

        await Android.RefreshDevicesAsync();
        if (_shutDown) return; // window closed while adb was answering
        _usbAddress = AirPlayReceiver.UsbTetherAddress();

        var targets = Android.Devices.Select(d => new CastTarget(d.Label, d)).ToList();
        targets.Add(IosTarget);
        _targets = targets;
        // First load: a tethered iPhone wins, then an Android device. Afterwards
        // keep a still-valid choice.
        if (!_loaded || !targets.Contains(_selected))
        {
            _selected = IsUsbConnected ? IosTarget : targets[0];
        }
        if (_selected.Device is not null) Android.SelectedSerial = _selected.Device.Serial;
        _loaded = true;
        RaiseAll();
    }

    public void Toggle()
    {
        if (_selected.IsAirPlay)
        {
            if (AirPlay.IsRunning) AirPlay.Stop(); else StartReceiver();
        }
        else
        {
            Android.Toggle();
        }
    }

    /// App exit: close the mirror windows, the receiver and the adb server.
    public void Shutdown()
    {
        _shutDown = true;
        AirPlay.Stop();
        Android.Shutdown();
    }

    // The firewall rule covers every profile (USB tether and Public Wi-Fi alike);
    // it is added once, with a UAC prompt, and found on later launches.
    private void StartReceiver()
    {
        if (!_shutDown) AirPlay.Start(Android.Fullscreen, viaUsb: true);
    }

    /// Options are command-line flags, so apply a change by restarting the receiver.
    private void RestartReceiver()
    {
        if (!AirPlay.IsRunning) return;
        AirPlay.Stop();
        StartReceiver();
    }

    private void RaiseAll() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
