using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Раздел настроек «Журнал»: строки журнала по вкладкам разделов, копирование и папка с файлом журнала.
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
    private LogTab _selectedTab;

    public DeviceLogViewModel()
    {
        Tabs = new[] { new LogTab("Все", null) }
            .Concat(Enum.GetValues<LogCategory>().Select(category => new LogTab(LogLine.CategoryName(category), category)))
            .ToList();

        _selectedTab = Tabs[0];

        _refreshTimer = new DispatcherTimer { Interval = RefreshInterval };
        _refreshTimer.Tick += (_, _) => Refresh();

        DeviceLog.Changed += (_, _) => _isDirty = true;
    }

    /// <summary>
    /// Вкладки: все строки и по одной на каждый раздел журнала.
    /// </summary>
    public IReadOnlyList<LogTab> Tabs { get; }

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

    partial void OnSelectedTabChanged(LogTab value)
    {
        _isDirty = true;
        Refresh();
    }

    [RelayCommand]
    private void Copy()
    {
        try
        {
            Clipboard.SetText(DeviceLog.GetText(SelectedTab.Category));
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
        Text = DeviceLog.GetText(SelectedTab.Category);
    }
}

/// <summary>
/// Вкладка журнала.
/// </summary>
/// <param name="Name">Название на вкладке.</param>
/// <param name="Category">Раздел журнала; null — все разделы.</param>
public sealed record LogTab(string Name, LogCategory? Category)
{
    public override string ToString() => Name;
}
