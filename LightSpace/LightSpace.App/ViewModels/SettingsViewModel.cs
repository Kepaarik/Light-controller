using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.App.Services;
using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Страница «Настройки»: каждое изменение сразу попадает в конфиг и сохраняется в файл.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    // Ползунок меняет значение на каждом шаге — пишем файл, только когда его отпустили
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private const string FileFilter = "Настройки Light Space (*.json)|*.json";

    private readonly AppConfig _config;
    private readonly DispatcherTimer _saveTimer;

    public SettingsViewModel(AppConfig config)
    {
        _config = config;

        _saveTimer = new DispatcherTimer { Interval = SaveDelay };
        _saveTimer.Tick += (_, _) => SaveNow();
    }

    /// <summary>
    /// Скрытый раздел с подробным журналом устройств.
    /// </summary>
    public DeviceLogViewModel Log { get; } = new();

    public bool LightingEnabled
    {
        get => _config.LightingEnabled;
        set => Update(_config.LightingEnabled, value, (c, v) => c.LightingEnabled = v);
    }

    public bool StartWithWindows
    {
        get => _config.StartWithWindows;
        set
        {
            if (Update(_config.StartWithWindows, value, (c, v) => c.StartWithWindows = v))
                StartupRegistration.Apply(value);
        }
    }

    /// <summary>
    /// Гасить свет, пока Windows заблокирована.
    /// </summary>
    public bool TurnOffWhenLocked
    {
        get => _config.TurnOffWhenLocked;
        set => Update(_config.TurnOffWhenLocked, value, (c, v) => c.TurnOffWhenLocked = v);
    }

    /// <summary>
    /// Загружены настройки из файла: чтобы они заработали, приложение нужно перезапустить с ними.
    /// </summary>
    public event Action<AppConfig>? Imported;

    /// <summary>
    /// Записывает копию настроек в файл, который выбрал пользователь.
    /// </summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Сохранить настройки", Filter = FileFilter, FileName = "Light Space.json" };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            ConfigStore.Export(_config, dialog.FileName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await Dialogs.ShowAsync("Не удалось сохранить настройки", e.Message);
        }
    }

    /// <summary>
    /// Заменяет настройки теми, что лежат в выбранном файле. Прежние остаются рядом с файлом настроек как config.json.bak.
    /// </summary>
    [RelayCommand]
    private async Task ImportAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Загрузить настройки", Filter = FileFilter };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var config = ConfigStore.Import(dialog.FileName);

            var confirmed = await Dialogs.ConfirmAsync("Заменить все настройки?",
                "Устройства, пресеты и расписание станут такими, как в файле. Приложение перезапустится, а копия нынешних настроек останется в config.json.bak.",
                "Заменить", isDanger: true);

            if (!confirmed)
                return;

            SaveNow();
            ConfigStore.KeepBackup();

            Imported?.Invoke(config);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            await Dialogs.ShowAsync("Не удалось загрузить настройки", e.Message);
        }
    }

    /// <summary>
    /// Версия этой сборки.
    /// </summary>
    public string VersionText => $"Версия {UpdateCheck.Current}";

    /// <summary>
    /// Найденный новый релиз; null — обновлений нет или их ещё не проверяли.
    /// </summary>
    public AvailableUpdate? FoundUpdate { get; private set; }

    public bool HasUpdate => FoundUpdate != null;

    public string UpdateText => FoundUpdate is { } update ? $"Доступна версия {update.Version}" : "";

    /// <summary>
    /// Проверяет, не вышла ли новая версия; ошибки сети молча пропускаются.
    /// </summary>
    public async Task CheckForUpdatesAsync()
    {
        FoundUpdate = await UpdateCheck.FindAsync();

        OnPropertyChanged(nameof(FoundUpdate));
        OnPropertyChanged(nameof(HasUpdate));
        OnPropertyChanged(nameof(UpdateText));
    }

    /// <summary>
    /// Открывает в браузере страницу найденного релиза.
    /// </summary>
    [RelayCommand]
    private void OpenUpdate()
    {
        if (FoundUpdate != null)
            Process.Start(new ProcessStartInfo(FoundUpdate.PageUrl) { UseShellExecute = true });
    }

    /// <summary>
    /// Сохраняет отложенные изменения сразу, например перед выходом.
    /// </summary>
    public void SaveNow()
    {
        _saveTimer.Stop();
        ConfigStore.Save(_config);
    }

    /// <summary>
    /// Сохраняет настройки чуть позже: частые изменения подряд дают одну запись в файл.
    /// </summary>
    public void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private bool Update<T>(T oldValue, T newValue, Action<AppConfig, T> apply, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (!SetProperty(oldValue, newValue, _config, apply, propertyName))
            return false;

        ScheduleSave();

        return true;
    }
}
