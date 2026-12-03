//
//  MainViewModel.cs
//  Portal
//
//  What the window binds to: one device list over both engines — Android
//  devices (ScreenCaster / scrcpy) plus a fixed AirPlay entry for iOS
//  (AirPlayReceiver / UxPlay) — and the combined cast state.
//

using System.ComponentModel;

namespace Portal;

/// An entry in the device picker. <c>Device</c> is null for the AirPlay entry.
public sealed record CastTarget(string Label, AndroidDevice? Device)
{
    public bool IsAirPlay => Device is null;
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private static readonly CastTarget AirPlayTarget = new("iPhone / iPad (AirPlay)", null);

    public event PropertyChangedEventHandler? PropertyChanged;

    public ScreenCaster Android { get; } = new();
    public AirPlayReceiver AirPlay { get; } = new();

    private List<CastTarget> _targets = [AirPlayTarget];
    private CastTarget _selected = AirPlayTarget;
    private bool _loaded;

    public MainViewModel()
    {
        // Everything here is derived from the two engines; refresh all bindings.
        Android.PropertyChanged += (_, _) => RaiseAll();
        AirPlay.PropertyChanged += (_, _) => RaiseAll();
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

    public bool IsCasting => Android.IsCasting || AirPlay.IsRunning;
    public bool IsNotCasting => !IsCasting;
    public bool CanCast => IsCasting || (_selected.IsAirPlay ? AirPlay.ToolAvailable : Android.CanCast);

    public ScreenCaster.CastStatus Status =>
        IsCasting ? ScreenCaster.CastStatus.Casting
        : _selected.IsAirPlay ? (AirPlay.Error is null ? ScreenCaster.CastStatus.Idle : ScreenCaster.CastStatus.Error)
        : Android.Status;

    public string StatusText
    {
        get
        {
            if (AirPlay.IsRunning)
            {
                return $"Ready — on the iPhone/iPad open Control Center → Screen Mirroring → “{AirPlayReceiver.ServerName}”.";
            }
            if (!_selected.IsAirPlay || Android.IsCasting) return Android.StatusText;
            if (AirPlay.Error is string error) return error;

            var ios = AirPlay.ToolAvailable
                ? "Press Cast, then pick this PC under Screen Mirroring on the iPhone/iPad (same Wi‑Fi)."
                : "iOS mirroring needs UxPlay — run scripts\\build_uxplay.ps1.";
            if (Android.Devices.Count > 0) return ios;
            var android = Android.ToolsAvailable
                ? "connect a device with USB debugging on, then Refresh."
                : Android.ToolStatus;
            return $"{ios} Android: {android}";
        }
    }

    public async Task RefreshDevicesAsync()
    {
        await Android.RefreshDevicesAsync();

        var targets = Android.Devices.Select(d => new CastTarget(d.Label, d)).ToList();
        targets.Add(AirPlayTarget);
        _targets = targets;
        // Prefer an Android device on first load; afterwards keep a still-valid choice.
        if (!_loaded || !targets.Contains(_selected)) _selected = targets[0];
        _loaded = true;
        if (_selected.Device is not null) Android.SelectedSerial = _selected.Device.Serial;
        RaiseAll();
    }

    public void Toggle()
    {
        if (IsCasting)
        {
            Android.Stop();
            AirPlay.Stop();
        }
        else if (_selected.IsAirPlay)
        {
            AirPlay.Start(Android.Fullscreen);
        }
        else
        {
            Android.Start();
        }
    }

    public void Stop()
    {
        Android.Stop();
        AirPlay.Stop();
    }

    private void RaiseAll() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}
