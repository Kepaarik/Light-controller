using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Devices.Tuya;
using LightSpace.Engine;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Известное устройство и настройки его подключения: ключ и вид контроллера Tuya.
/// </summary>
public sealed partial class DeviceItemViewModel : ObservableObject
{
    private readonly DeviceManager _manager;
    private readonly Action _settingsChanged;

    [ObservableProperty]
    private string _localKey;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOldController))]
    private TuyaDpScheme _dataPoints;

    public DeviceItemViewModel(ManagedDevice device, DeviceManager manager, Action settingsChanged)
    {
        Device = device;
        _manager = manager;
        _settingsChanged = settingsChanged;

        _localKey = device.Settings.LocalKey ?? "";
        _dataPoints = DeviceManager.DataPointsOf(device);
    }

    public ManagedDevice Device { get; }

    public string Name => Device.Name;

    /// <summary>
    /// Устройству нужен локальный ключ для управления по сети (Tuya).
    /// </summary>
    public bool NeedsNetworkKey => Device.Device is TuyaDevice || Device.Id.StartsWith("tuya:", StringComparison.Ordinal);

    /// <summary>
    /// Старый контроллер Tuya: точки данных 1–5 (V1); false — 20–24 (V2), как у большинства лент.
    /// </summary>
    public bool IsOldController
    {
        get => DataPoints == TuyaDpScheme.V1;
        set => DataPoints = value ? TuyaDpScheme.V1 : TuyaDpScheme.V2;
    }

    [RelayCommand]
    private void SaveNetworkKey()
    {
        _manager.SetNetworkKey(Device, LocalKey, DataPoints);
        _settingsChanged();
    }
}
