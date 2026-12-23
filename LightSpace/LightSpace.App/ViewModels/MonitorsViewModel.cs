using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Sources;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Страница «Мониторы»: у каждого монитора своя лента, ориентация и раскладка. Когда группа ленты играет экран,
/// лента берёт цвета краёв своего монитора.
/// </summary>
public sealed partial class MonitorsViewModel : ObservableObject
{
    private readonly AppConfig _config;
    private readonly DeviceManager _deviceManager;
    private readonly Action _changed;
    private readonly Func<string, Task> _forgetStrip;

    /// <summary>
    /// changed — привязка или раскладка поменялась: движку нужен новый снимок, настройки надо сохранить;
    /// forgetStrip — удалить ленту из приложения, спросив подтверждение.
    /// </summary>
    public MonitorsViewModel(AppConfig config, DeviceManager deviceManager, Action changed, Func<string, Task> forgetStrip)
    {
        _config = config;
        _deviceManager = deviceManager;
        _changed = changed;
        _forgetStrip = forgetStrip;

        Refresh();
    }

    public ObservableCollection<MonitorItemViewModel> Items { get; } = new();

    /// <summary>
    /// Монитор, открытый на странице.
    /// </summary>
    [ObservableProperty]
    private MonitorItemViewModel? _selected;

    /// <summary>
    /// Ленты в боковой панели: все устройства и монитор, к которому каждое привязано.
    /// </summary>
    public IReadOnlyList<StripItem> Strips => (Items.FirstOrDefault()?.Devices ?? Array.Empty<MonitorDeviceOption>())
        .Where(d => d.Id != null)
        .Select(d => new StripItem(d.Id!, d.Name, d.LedCount, Items.FirstOrDefault(i => i.Device.Id == d.Id)?.ShortTitle))
        .ToList();

    /// <summary>
    /// Лента, открытая в правой панели; null — лент нет.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedStrip), nameof(IsStripBoundHere), nameof(IsLayoutShown), nameof(IsPlainStripHere), nameof(HasStrip), nameof(NotBoundText))]
    private string? _selectedStripId;

    public StripItem? SelectedStrip => Strips.FirstOrDefault(s => s.Id == SelectedStripId);

    /// <summary>
    /// Открытая лента висит вокруг открытого монитора: справа видна её раскладка.
    /// </summary>
    public bool IsStripBoundHere => SelectedStripId != null && Selected?.Device.Id == SelectedStripId;

    /// <summary>
    /// Справа видна раскладка: открытая лента адресная и висит вокруг открытого монитора.
    /// </summary>
    public bool IsLayoutShown => IsStripBoundHere && Selected!.HasLayout;

    /// <summary>
    /// Открытая лента одного цвета висит вокруг открытого монитора: раскладки у неё нет.
    /// </summary>
    public bool IsPlainStripHere => IsStripBoundHere && !Selected!.HasLayout;

    /// <summary>
    /// Ленты есть: справа видна открытая лента и её привязка.
    /// </summary>
    public bool HasStrip => SelectedStrip != null;

    /// <summary>
    /// Подпись на кнопке привязки.
    /// </summary>
    public string BindText => $"Привязать к монитору {Selected?.Info.Number}";

    /// <summary>
    /// Где сейчас открытая лента, если не на открытом мониторе.
    /// </summary>
    public string NotBoundText => SelectedStrip?.MonitorTitle is { } monitor
        ? $"Лента привязана к другому монитору: {monitor}. Привязка сюда снимет её оттуда."
        : "Лента не привязана ни к одному монитору.";

    /// <summary>
    /// Мониторов подключено — подпись внизу боковой панели.
    /// </summary>
    public string MonitorCountText => $"Мониторов подключено: {Items.Count}";

    /// <summary>
    /// Привязать открытую ленту к открытому монитору.
    /// </summary>
    [RelayCommand]
    private void Bind()
    {
        if (Selected == null || SelectedStrip == null)
            return;

        Selected.Device = Selected.Devices.First(d => d.Id == SelectedStrip.Id);
    }

    /// <summary>
    /// Удалить открытую ленту из приложения.
    /// </summary>
    [RelayCommand]
    private async Task DeleteStripAsync()
    {
        if (SelectedStripId is { } id)
            await _forgetStrip(id);
    }

    partial void OnSelectedStripIdChanged(string? value)
    {
        // Привязанная лента открывает свой монитор; без открытой ленты монитор остаётся прежним
        var monitor = Items.FirstOrDefault(i => value != null && i.Device.Id == value);

        if (monitor != null)
            Selected = monitor;
    }

    partial void OnSelectedChanged(MonitorItemViewModel? value)
    {
        OnPropertyChanged(nameof(IsStripBoundHere));
        OnPropertyChanged(nameof(IsLayoutShown));
        OnPropertyChanged(nameof(IsPlainStripHere));
        OnPropertyChanged(nameof(BindText));
    }

    private void NotifyStrips()
    {
        var openedStripId = SelectedStripId;

        OnPropertyChanged(nameof(Strips));

        // Список на странице, пересобираясь, сбрасывает выбор — открытая лента остаётся открытой
        SelectedStripId = openedStripId;

        OnPropertyChanged(nameof(SelectedStrip));
        OnPropertyChanged(nameof(IsStripBoundHere));
        OnPropertyChanged(nameof(IsLayoutShown));
        OnPropertyChanged(nameof(IsPlainStripHere));
        OnPropertyChanged(nameof(HasStrip));
        OnPropertyChanged(nameof(NotBoundText));
        OnPropertyChanged(nameof(MonitorCountText));
    }

    /// <summary>
    /// Перечитывает мониторы и устройства: их могли подключить или отключить.
    /// </summary>
    public void Refresh()
    {
        var devices = new List<MonitorDeviceOption> { new(null, "Без ленты", 0) };

        devices.AddRange(_deviceManager.Devices.Select(d => new MonitorDeviceOption(d.Id, d.Name, d.Capabilities?.LedCount)));

        var selectedKey = Selected?.Info.Key;

        Items.Clear();

        foreach (var info in Monitors.List())
            Items.Add(new MonitorItemViewModel(info, ConfigOf(info.Key), devices, OnDeviceChanged, _changed));

        // Открытый монитор остаётся открытым, пока он подключён
        Selected = Items.FirstOrDefault(i => i.Info.Key == selectedKey) ?? Items.FirstOrDefault();

        // Открытая лента остаётся открытой, пока она есть; иначе открыта лента открытого монитора или первая
        if (Strips.All(strip => strip.Id != SelectedStripId))
            SelectedStripId = Selected?.Device.Id ?? Strips.FirstOrDefault()?.Id;

        NotifyStrips();
    }

    /// <summary>
    /// Настройки монитора; у нового монитора они появляются при первом показе.
    /// </summary>
    private MonitorConfig ConfigOf(string monitorKey)
    {
        var monitor = _config.Monitors.FirstOrDefault(m => m.MonitorKey == monitorKey);

        if (monitor == null)
        {
            monitor = new MonitorConfig { MonitorKey = monitorKey };
            _config.Monitors.Add(monitor);
        }

        return monitor;
    }

    /// <summary>
    /// Лента висит только вокруг одного монитора: выбранная для этого снимается с остальных.
    /// </summary>
    private void OnDeviceChanged(MonitorItemViewModel changed)
    {
        NotifyStrips();

        if (changed.Config.DeviceId == null)
            return;

        foreach (var monitor in _config.Monitors.Where(m => m != changed.Config && m.DeviceId == changed.Config.DeviceId))
            monitor.DeviceId = null;

        foreach (var item in Items.Where(i => i != changed && i.Config.DeviceId == null && i.Device.Id != null))
            item.ClearDevice();

        NotifyStrips();
    }
}

/// <summary>
/// Лента в боковой панели страницы мониторов.
/// </summary>
/// <param name="LedCount">Светодиодов у адресной ленты; 0 — устройство одного цвета, null — сейчас не подключено.</param>
/// <param name="MonitorTitle">Монитор, к которому лента привязана; null — не привязана.</param>
public sealed record StripItem(string Id, string Name, int? LedCount, string? MonitorTitle)
{
    public string MonitorText => MonitorTitle ?? "Не привязана";

    /// <summary>
    /// Что за лента: адресная и сколько светодиодов или одного цвета; пока она не подключена, это неизвестно.
    /// </summary>
    public string Details => LedCount switch
    {
        null => "Не подключена",
        0 => "Один цвет на всю ленту",
        _ => $"Адресная · {LedCount} LED"
    };
}
