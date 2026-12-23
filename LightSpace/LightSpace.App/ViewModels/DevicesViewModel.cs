using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.App.Services;
using LightSpace.Engine;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Известные устройства: поиск, сводка связи для меню трея и переподключение пропавших.
/// </summary>
public sealed partial class DevicesViewModel : ObservableObject
{
    // Как часто обновляется состояние связи устройств
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(500);

    // Паузы между попытками переподключить пропавшие устройства: чем дольше их нет, тем реже поиск
    private static readonly TimeSpan[] ReconnectDelays =
    {
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(5)
    };

    private readonly DeviceManager _manager;
    private readonly Action _settingsChanged;
    private readonly DispatcherTimer _refreshTimer;
    private readonly DispatcherTimer _reconnectTimer;

    // Сколько попыток переподключения подряд не вернули все устройства
    private int _reconnectAttempt;

    public DevicesViewModel(DeviceManager manager, Action settingsChanged)
    {
        _manager = manager;
        _settingsChanged = settingsChanged;

        _manager.DevicesChanged += (_, _) => Sync();
        Sync();

        _refreshTimer = new DispatcherTimer { Interval = RefreshInterval };
        _refreshTimer.Tick += (_, _) => RefreshConnection();
        _refreshTimer.Start();

        _reconnectTimer = new DispatcherTimer { Interval = ReconnectDelays[0] };
        _reconnectTimer.Tick += async (_, _) => await ReconnectAsync();
        _reconnectTimer.Start();
    }

    /// <summary>
    /// Сколько известных устройств сейчас не на связи: не найдены или команды до них не доходят.
    /// </summary>
    public int ProblemCount => Items.Count(i => i.Device.Status is DeviceStatus.NotFound or DeviceStatus.Failing);

    /// <summary>
    /// Сколько известных устройств на связи, например «На связи 3 из 4».
    /// </summary>
    public string ConnectionText => Items.Count == 0
        ? "Устройства не найдены"
        : $"На связи {Items.Count(i => i.Device.Status == DeviceStatus.Connected)} из {Items.Count}";

    /// <summary>
    /// Сколько устройств не на связи, например «Нет связи: 1»; пусто, если все на связи.
    /// </summary>
    public string ProblemText => ProblemCount > 0 ? $"Нет связи: {ProblemCount}" : "";

    /// <summary>
    /// Пробует переподключить пропавшие устройства сразу, не дожидаясь очередной попытки, — например, после сна компьютера.
    /// </summary>
    public void ReconnectSoon()
    {
        _reconnectAttempt = 0;
        _reconnectTimer.Stop();
        _reconnectTimer.Interval = ReconnectDelays[0];
        _reconnectTimer.Start();
    }

    public ObservableCollection<DeviceItemViewModel> Items { get; } = new();

    public bool IsSearching => _manager.IsSearching;

    /// <summary>
    /// Ищет устройства всеми способами подключения; найденные сразу начинают показывать текущий эффект.
    /// </summary>
    [RelayCommand]
    private async Task FindAsync()
    {
        if (_manager.IsSearching)
            return;

        await _manager.DiscoverAsync();
        _settingsChanged();
    }

    /// <summary>
    /// Убирает устройство из списка вместе с его ключом.
    /// </summary>
    [RelayCommand]
    private async Task ForgetAsync(DeviceItemViewModel? item)
    {
        if (item == null)
            return;

        var confirmed = await Dialogs.ConfirmAsync($"Забыть «{item.Name}»?",
            "Устройство пропадёт из списка вместе с ключом. Если оно включено, следующий поиск найдёт его снова.", "Забыть",
            isDanger: true);

        if (!confirmed)
            return;

        _manager.Forget(item.Device);
        _settingsChanged();
    }

    /// <summary>
    /// Приводит список к составу устройств менеджера, сохраняя порядок.
    /// </summary>
    private void Sync()
    {
        foreach (var item in Items.Where(i => !_manager.Devices.Contains(i.Device)).ToList())
            Items.Remove(item);

        for (var i = 0; i < _manager.Devices.Count; i++)
        {
            var device = _manager.Devices[i];

            if (Items.All(item => item.Device != device))
                Items.Insert(i, new DeviceItemViewModel(device, _manager, _settingsChanged));
        }

        RefreshConnection();

        OnPropertyChanged(nameof(IsSearching));
    }

    private void RefreshConnection()
    {
        OnPropertyChanged(nameof(ProblemCount));
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(ProblemText));
    }

    /// <summary>
    /// Очередная попытка переподключения; пока не все устройства на связи, следующая — через паузу подлиннее.
    /// </summary>
    private async Task ReconnectAsync()
    {
        _reconnectTimer.Stop();

        try
        {
            if (await _manager.ReconnectAsync() > 0)
                _settingsChanged();
        }
        catch (Exception e)
        {
            Trace.WriteLine($"Light Space: переподключение устройств не удалось: {e}");
        }

        _reconnectAttempt = _manager.HasMissingDevices ? Math.Min(_reconnectAttempt + 1, ReconnectDelays.Length - 1) : 0;
        _reconnectTimer.Interval = ReconnectDelays[_reconnectAttempt];
        _reconnectTimer.Start();
    }
}
