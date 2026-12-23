using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LightSpace.App.Controls;
using LightSpace.Core;
using LightSpace.Engine;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Найденное устройство в левом меню и в шапке его страницы: название, состояние связи и живые цвета,
/// которые сейчас уходят на него.
/// </summary>
public sealed partial class LiveDeviceViewModel : ObservableObject
{
    private readonly ManagedDevice _device;
    private readonly ColorBitmap _bitmap;

    // Состояние связи, которое сейчас показано: меняется само, без пересборки устройств
    private DeviceStatus _status;

    /// <summary>
    /// Устройство само играет встроенный эффект: его цвета приложению неизвестны.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private bool _isBuiltinPlaying;

    /// <summary>
    /// Почему в списке не видно живых цветов устройства: нет связи, выключено или играет эффект контроллера; пусто — цвета видны.
    /// </summary>
    public string Summary => _status != DeviceStatus.Connected ? StatusTitle
        : !IsOn ? "Выключено"
        : IsBuiltinPlaying ? "Эффект контроллера"
        : "";

    /// <summary>
    /// Устройство отмечено для группового контроля: цвет, яркость и эффект открытого устройства играют и на нём.
    /// </summary>
    [ObservableProperty]
    private bool _isInGroup;

    /// <summary>
    /// Пресет настраивают, и устройство отмечено в нём: при сохранении его подсветка попадёт в пресет.
    /// </summary>
    [ObservableProperty]
    private bool _isInPreset;

    public LiveDeviceViewModel(ManagedDevice device)
    {
        var capabilities = device.Capabilities;

        _device = device;
        _status = device.Status;

        Id = device.Id;
        Name = device.Name;
        IsConnected = device.Device != null;
        IsKeyboard = capabilities?.IsKeyboard == true;
        IsStrip = capabilities is { IsAddressable: true, IsKeyboard: false };

        KindText = capabilities switch
        {
            null when device.Settings.Protocol.Length > 0 => device.Settings.Protocol,
            null => "Устройство",
            { IsKeyboard: true } => "Клавиатура",
            { IsAddressable: true } => $"Лента, {capabilities.LedCount} светодиодов",
            _ => "Один цвет на всё устройство"
        };

        // У ленты — по точке на светодиод; у клавиатуры и устройства одного цвета — одна точка
        _bitmap = new ColorBitmap(IsStrip ? capabilities!.LedCount : 1, 1);
        _bitmap.Write(Array.Empty<RgbColor>());
    }

    public string Id { get; }

    public string Name { get; }

    /// <summary>
    /// Устройство подключено; неподключённому настраивать нечего — команды до него не дойдут.
    /// </summary>
    public bool IsConnected { get; }

    /// <summary>
    /// Подсветка устройства включена; выключенное не светится, и живых цветов у него нет.
    /// </summary>
    public bool IsOn => _device.Settings.IsOn;

    /// <summary>
    /// Что это за устройство; у неподключённого — как оно подключается.
    /// </summary>
    public string KindText { get; }

    public bool IsKeyboard { get; }

    /// <summary>
    /// Адресная лента: её можно повесить за монитор.
    /// </summary>
    public bool IsStrip { get; }

    /// <summary>
    /// Состояние связи с устройством.
    /// </summary>
    public DeviceStatus Status => _status;

    public string StatusTitle => _status switch
    {
        DeviceStatus.Connected => "Подключено",
        DeviceStatus.NeedsSetup => "Нужна настройка",
        DeviceStatus.Failing => "Нет связи",
        _ => "Не найдено"
    };

    /// <summary>
    /// Полоса живых цветов устройства.
    /// </summary>
    public Brush Preview => _bitmap.Brush;

    /// <summary>
    /// Показывает цвета, ушедшие на устройство, с их яркостью; null — устройство сейчас не светится.
    /// </summary>
    public void Show(IReadOnlyList<RgbColor>? colors, int brightness)
    {
        // У клавиатуры одна точка — средний цвет клавиш
        if (IsKeyboard && colors is { Count: > 0 })
            colors = new[] { Average(colors) };

        _bitmap.Write(colors ?? Array.Empty<RgbColor>(), brightness);
    }

    /// <summary>
    /// Показывает новое состояние связи, если оно сменилось.
    /// </summary>
    public void RefreshStatus()
    {
        if (_device.Status == _status)
            return;

        _status = _device.Status;
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(Summary));
    }

    private static RgbColor Average(IReadOnlyList<RgbColor> colors)
    {
        int r = 0, g = 0, b = 0;

        foreach (var color in colors)
        {
            r += color.R;
            g += color.G;
            b += color.B;
        }

        return new RgbColor((byte)(r / colors.Count), (byte)(g / colors.Count), (byte)(b / colors.Count));
    }
}
