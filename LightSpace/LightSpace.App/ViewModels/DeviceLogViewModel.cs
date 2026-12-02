using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Раздел настроек «Журнал»: вкладки приложения, поиска и каждого устройства, копирование и папка с файлом журнала.
/// </summary>
public sealed partial class DeviceLogViewModel : ObservableObject
{
    // Строки приходят из любых потоков и иногда очень часто — текст в окне обновляется не чаще этого
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(500);

    private readonly DispatcherTimer _refreshTimer;

    private volatile bool _isDirty = true;

    [ObservableProperty]
    private string _text = "";

    [ObservableProperty]
    private LogTab? _selectedTab;

    public DeviceLogViewModel()
    {
        _refreshTimer = new DispatcherTimer { Interval = RefreshInterval };
        _refreshTimer.Tick += (_, _) => Refresh();

        DeviceLog.Changed += (_, _) => _isDirty = true;

        UpdateTabs();

        // ВРЕМЕННО: вкладка проверки отдельных светодиодов
        Tabs.Add(new LogTab(LedTestTabId, "Тест диодов"));

        SelectedTab = Tabs[0];
    }

    // ВРЕМЕННО: идентификатор вкладки «Тест диодов» — вместо строк журнала на ней проверка светодиодов
    public const string LedTestTabId = "led-test";

    /// <summary>
    /// ВРЕМЕННО: открыта вкладка «Тест диодов».
    /// </summary>
    public bool IsLedTest => SelectedTab?.Id == LedTestTabId;

    /// <summary>
    /// Вкладки: приложение, поиск и по одной на каждое устройство, которое писало в журнал.
    /// </summary>
    public ObservableCollection<LogTab> Tabs { get; } = new();

    /// <summary>
    /// Раздел на экране — текст обновляется; скрыт — не тратит время на текст, который никто не видит.
    /// </summary>
    public void SetVisible(bool isVisible)
    {
        if (!isVisible)
        {
            _refreshTimer.Stop();
            return;
        }

        Refresh();
        _refreshTimer.Start();
    }

    partial void OnSelectedTabChanged(LogTab? value)
    {
        OnPropertyChanged(nameof(IsLedTest));

        _isDirty = true;
        Refresh();
    }

    [RelayCommand]
    private void Copy()
    {
        if (SelectedTab is null)
            return;

        try
        {
            Clipboard.SetText(DeviceLog.GetText(SelectedTab.Id));
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException)
        {
            // Буфер обмена занят другим приложением — можно нажать ещё раз
        }
    }

    [RelayCommand]
    private void Clear()
    {
        DeviceLog.Clear();
    }

    /// <summary>
    /// Открывает папку с файлом журнала приложения log.txt.
    /// </summary>
    [RelayCommand]
    private void OpenFolder()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightSpace");

        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private void Refresh()
    {
        if (!_isDirty)
            return;

        _isDirty = false;

        UpdateTabs();
        Text = SelectedTab is null ? "" : DeviceLog.GetText(SelectedTab.Id);
    }

    /// <summary>
    /// Добавляет вкладки новых источников и обновляет названия: устройство могло получить другое имя.
    /// </summary>
    private void UpdateTabs()
    {
        foreach (var (id, name) in DeviceLog.GetSources())
        {
            var tab = Tabs.FirstOrDefault(t => t.Id == id);

            if (tab is null)
                Tabs.Add(new LogTab(id, name));
            else
                tab.Name = name;
        }
    }
}

/// <summary>
/// Вкладка журнала: строки одного источника — приложения, поиска или устройства.
/// </summary>
public sealed partial class LogTab : ObservableObject
{
    [ObservableProperty]
    private string _name;

    public LogTab(string id, string name)
    {
        Id = id;
        _name = name;
    }

    /// <summary>
    /// Идентификатор источника в журнале.
    /// </summary>
    public string Id { get; }
}
