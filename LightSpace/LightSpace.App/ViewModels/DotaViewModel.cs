using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.App.Services;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Dota;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Событие матча на странице «Dota 2»: откликается ли подсветка и каким цветом.
/// </summary>
public sealed class DotaEventRow : ObservableObject
{
    private readonly DotaEventConfig _settings;
    private readonly Action _changed;

    public DotaEventRow(DotaEventConfig settings, string title, string description, Action changed)
    {
        _settings = settings;
        _changed = changed;

        Title = title;
        Description = description;
    }

    public string Title { get; }

    public string Description { get; }

    public bool IsEnabled
    {
        get => _settings.IsEnabled;
        set
        {
            if (value == _settings.IsEnabled)
                return;

            _settings.IsEnabled = value;
            OnPropertyChanged();
            _changed();
        }
    }

    public RgbColor Color
    {
        get => RgbColor.TryParse(_settings.Color, out var color) ? color : RgbColor.White;
        set
        {
            if (value == Color)
                return;

            _settings.Color = value.ToHex();
            OnPropertyChanged();
            _changed();
        }
    }
}

/// <summary>
/// Страница «Dota 2»: подключение игры, что из матча показывать на подсветке и какой профиль включать на время матча.
/// Каждое изменение сразу попадает в конфиг, а поток кадров получает новый снимок.
/// </summary>
public sealed partial class DotaViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    // Полоски здоровья и маны на странице движутся плавно, поэтому обновляются чаще остального
    private static readonly TimeSpan BarsInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Имя процесса игры без .exe.
    /// </summary>
    public const string GameProcessName = "dota2";

    private readonly DotaConfig _config;
    private readonly DotaFeed _feed;
    private readonly DotaGsiListener _listener;
    private readonly Action _changed;
    private readonly Action<bool> _matchChanged;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _barsTimer;

    /// <summary>
    /// changed вызывается после каждой правки настроек; matchChanged — когда матч начался (true) или закончился (false),
    /// уже в потоке окна.
    /// </summary>
    public DotaViewModel(DotaConfig config, DotaFeed feed, ObservableCollection<ProfileOption> profiles, Action changed,
        Action<bool> matchChanged)
    {
        _config = config;
        _feed = feed;
        _changed = changed;
        _matchChanged = matchChanged;
        _dispatcher = Dispatcher.CurrentDispatcher;

        Profiles = profiles;
        _listener = new DotaGsiListener(feed, token: config.Token);

        Events =
        [
            new(config.EventOf(DotaEventKind.Death), "Смерть героя", "Когда герой погибает", OnEdited),
            new(config.EventOf(DotaEventKind.UltimateReady), "Ультимейт готов", "Когда ультимейт снова можно использовать", OnEdited),
            new(config.EventOf(DotaEventKind.Night), "Наступила ночь", "При смене дня на ночь", OnEdited),
            new(config.EventOf(DotaEventKind.Day), "Наступил день", "При смене ночи на день", OnEdited),
            new(config.EventOf(DotaEventKind.Damage), "Получен урон", "Только на устройствах одного цвета; на лентах со светодиодами здоровье видно на полоске", OnEdited)
        ];

        // Папка игры ищется сама, пока её не нашли или не выбрали руками
        if (!DotaGsiConfigFile.IsGameFolder(config.GameFolder))
            config.GameFolder = DotaGsiConfigFile.FindGameFolder() ?? "";

        RefreshInstalledFile();

        _feed.MatchChanged += OnFeedMatchChanged;

        _timer = new DispatcherTimer { Interval = RefreshInterval };
        _timer.Tick += (_, _) =>
        {
            SyncListeningWithGame();
            RefreshStatus();
        };

        _barsTimer = new DispatcherTimer { Interval = BarsInterval };
        _barsTimer.Tick += (_, _) => RefreshBars();

        ApplyListening();
    }

    /// <summary>
    /// Профили, из которых выбирают тот, что включается на время матча.
    /// </summary>
    public ObservableCollection<ProfileOption> Profiles { get; }

    /// <summary>
    /// События матча, на которые подсветка откликается.
    /// </summary>
    public IReadOnlyList<DotaEventRow> Events { get; }

    public bool IsEnabled
    {
        get => _config.IsEnabled;
        set
        {
            if (value == _config.IsEnabled)
                return;

            _config.IsEnabled = value;
            OnPropertyChanged();

            ApplyListening();
            OnEdited();
        }
    }

    public bool ShowBars
    {
        get => _config.ShowBars;
        set
        {
            if (value == _config.ShowBars)
                return;

            _config.ShowBars = value;
            OnPropertyChanged();
            OnEdited();
        }
    }

    public RgbColor HealthColor
    {
        get => RgbColor.TryParse(_config.HealthColor, out var color) ? color : RgbColor.White;
        set
        {
            if (value == HealthColor)
                return;

            _config.HealthColor = value.ToHex();
            OnPropertyChanged();
            OnPropertyChanged(nameof(HealthBrush));
            OnEdited();
        }
    }

    public RgbColor ManaColor
    {
        get => RgbColor.TryParse(_config.ManaColor, out var color) ? color : RgbColor.White;
        set
        {
            if (value == ManaColor)
                return;

            _config.ManaColor = value.ToHex();
            OnPropertyChanged();
            OnPropertyChanged(nameof(ManaBrush));
            OnEdited();
        }
    }

    public bool IsProfileSwitchEnabled
    {
        get => _config.IsProfileSwitchEnabled;
        set
        {
            if (value == _config.IsProfileSwitchEnabled)
                return;

            _config.IsProfileSwitchEnabled = value;
            OnPropertyChanged();
            OnEdited();
        }
    }

    /// <summary>
    /// Профиль, который включается с началом матча; null — не выбран.
    /// </summary>
    public ProfileOption? SelectedProfile
    {
        get => Profiles.FirstOrDefault(p => p.Settings.Id == _config.ProfileId);
        set
        {
            if (value?.Settings.Id == _config.ProfileId)
                return;

            _config.ProfileId = value?.Settings.Id;
            OnPropertyChanged();
            OnEdited();
        }
    }

    public bool RestoreAfterMatch
    {
        get => _config.RestoreAfterMatch;
        set
        {
            if (value == _config.RestoreAfterMatch)
                return;

            _config.RestoreAfterMatch = value;
            OnPropertyChanged();
            OnEdited();
        }
    }

    public bool IsGameFound => DotaGsiConfigFile.IsGameFolder(_config.GameFolder);

    public string GameFolderText => IsGameFound ? _config.GameFolder : "Dota 2 не найдена";

    /// <summary>
    /// Файл интеграции записан в папку игры.
    /// </summary>
    public bool IsInstalled => DotaGsiConfigFile.IsInstalled(_config.GameFolder);

    public bool CanInstall => IsGameFound && !IsInstalled;

    /// <summary>
    /// Что сейчас с подключением: выключено, ждём игру, игра подключена или идёт матч.
    /// </summary>
    public string StatusText
    {
        get
        {
            if (!IsEnabled)
                return "Синхронизация выключена";

            if (_listener.Error is { } error)
                return error;

            if (!_feed.IsConnected)
                return "Ждём Dota 2";

            return _feed.State.IsInMatch ? "Идёт матч" : "Dota 2 подключена, матч не идёт";
        }
    }

    /// <summary>
    /// Игра подключена и присылает состояние.
    /// </summary>
    public bool IsConnected => IsEnabled && _feed.IsConnected;

    /// <summary>
    /// Что осталось сделать, чтобы игра начала присылать состояние матча.
    /// </summary>
    public string LaunchHint => IsConnected ? "Игра на связи"
        : IsEnabled ? "Игра читает файл при запуске: запустите Dota 2 или перезапустите, если она уже открыта"
        : "Включите синхронизацию — выключатель рядом с заголовком";

    /// <summary>
    /// Идёт матч, и у героя есть здоровье и мана: полоски на странице живые.
    /// </summary>
    public bool HasHero => IsEnabled && _feed.Bars != null;

    /// <summary>
    /// Доля здоровья, которую сейчас показывает подсветка, 0–1; без героя — полная полоска как образец цвета.
    /// </summary>
    public double HealthShare => HasHero && _feed.Bars is { } bars ? bars.HealthAt(Stopwatch.GetTimestamp()) : 1;

    public double ManaShare => HasHero && _feed.Bars is { } bars ? bars.ManaAt(Stopwatch.GetTimestamp()) : 1;

    public string HealthText => HasHero ? $"{_feed.State.Health} / {_feed.State.MaxHealth}" : "Нет данных";

    public string ManaText => HasHero ? $"{_feed.State.Mana} / {_feed.State.MaxMana}" : "Нет данных";

    public Brush HealthBrush => BrushOf(HealthColor);

    public Brush ManaBrush => BrushOf(ManaColor);

    private static SolidColorBrush BrushOf(RgbColor color)
    {
        var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        brush.Freeze();

        return brush;
    }

    /// <summary>
    /// Страница на экране: её полоски здоровья и маны движутся, как на подсветке. Скрытая страница их не считает.
    /// </summary>
    public void SetVisible(bool isVisible)
    {
        if (isVisible)
            _barsTimer.Start();
        else
            _barsTimer.Stop();

        RefreshBars();
    }

    private void RefreshBars()
    {
        OnPropertyChanged(nameof(HasHero));
        OnPropertyChanged(nameof(HealthShare));
        OnPropertyChanged(nameof(ManaShare));
        OnPropertyChanged(nameof(HealthText));
        OnPropertyChanged(nameof(ManaText));
    }

    /// <summary>
    /// Находит папку игры среди библиотек Steam.
    /// </summary>
    [RelayCommand]
    private async Task FindGameAsync()
    {
        var folder = DotaGsiConfigFile.FindGameFolder();

        if (folder == null)
        {
            await Dialogs.ShowAsync("Dota 2 не нашлась", "В библиотеках Steam игры нет. Выберите её папку вручную: она называется «dota 2 beta».");
            return;
        }

        SetGameFolder(folder);
    }

    /// <summary>
    /// Папка игры, которую выбрал пользователь.
    /// </summary>
    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Папка Dota 2 («dota 2 beta»)" };

        if (dialog.ShowDialog() != true)
            return;

        if (!DotaGsiConfigFile.IsGameFolder(dialog.FolderName))
        {
            await Dialogs.ShowAsync("Здесь нет Dota 2", "В выбранной папке нет игры. Нужна папка «dota 2 beta», внутри которой лежит папка game.");
            return;
        }

        SetGameFolder(dialog.FolderName);
    }

    /// <summary>
    /// Файл интеграции, записанный прежней версией, не содержит секрета, и приёмник не принял бы от игры ничего:
    /// такой файл записывается заново. Файл, которого нет, не создаётся — его устанавливает сам пользователь.
    /// </summary>
    private void RefreshInstalledFile()
    {
        try
        {
            if (DotaGsiConfigFile.IsInstalled(_config.GameFolder) && !DotaGsiConfigFile.IsCurrent(_config.GameFolder, _config.Token))
                DotaGsiConfigFile.Install(_config.GameFolder, _config.Token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Папка игры закрыта по правам: пользователь установит файл кнопкой и увидит причину
            Trace.TraceWarning($"Light Space: не удалось обновить файл интеграции Dota 2: {e.Message}");
        }
    }

    /// <summary>
    /// Записывает файл интеграции в папку игры.
    /// </summary>
    [RelayCommand]
    private async Task InstallAsync()
    {
        try
        {
            DotaGsiConfigFile.Install(_config.GameFolder, _config.Token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await Dialogs.ShowAsync("Не удалось записать файл", e.Message);
            return;
        }

        RefreshStatus();

        await Dialogs.ShowAsync("Файл записан", "Игра читает его при запуске: запустите Dota 2 или перезапустите, если она уже открыта.");
    }

    /// <summary>
    /// Убирает файл интеграции из папки игры.
    /// </summary>
    [RelayCommand]
    private async Task UninstallAsync()
    {
        try
        {
            DotaGsiConfigFile.Uninstall(_config.GameFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            await Dialogs.ShowAsync("Не удалось убрать файл", e.Message);
            return;
        }

        RefreshStatus();
    }

    /// <summary>
    /// Профиль удалён: если он был выбран для матча, выбор снимается.
    /// </summary>
    public void ProfileDeleted(string profileId)
    {
        if (_config.ProfileId != profileId)
            return;

        _config.ProfileId = null;
        OnPropertyChanged(nameof(SelectedProfile));
    }

    /// <summary>
    /// Останавливает приём состояния игры.
    /// </summary>
    public void Dispose()
    {
        _feed.MatchChanged -= OnFeedMatchChanged;
        _timer.Stop();
        _barsTimer.Stop();
        _listener.Dispose();
    }

    private void SetGameFolder(string folder)
    {
        _config.GameFolder = folder;

        RefreshInstalledFile();
        RefreshStatus();
        OnEdited();
    }

    /// <summary>
    /// Приёмник открывает порт только пока запущена Dota 2: без игры слушать нечего. Проверка идёт раз в секунду, пока
    /// синхронизация включена.
    /// </summary>
    private void ApplyListening()
    {
        if (_config.IsEnabled)
        {
            SyncListeningWithGame();
            _timer.Start();
        }
        else
        {
            _listener.Stop();
            _timer.Stop();
        }

        RefreshStatus();
    }

    private void SyncListeningWithGame()
    {
        if (IsGameRunning())
            _listener.Start();
        else
            _listener.Stop();
    }

    private static bool IsGameRunning()
    {
        var processes = Process.GetProcessesByName(GameProcessName);

        foreach (var process in processes)
            process.Dispose();

        return processes.Length > 0;
    }

    private void OnEdited()
    {
        _changed();
    }

    /// <summary>
    /// Игра сообщила о начале или конце матча в чужом потоке: дальше всё идёт в потоке окна.
    /// </summary>
    private void OnFeedMatchChanged(bool isInMatch)
    {
        _dispatcher.BeginInvoke(() =>
        {
            RefreshStatus();
            _matchChanged(isInMatch);
        });
    }

    private void RefreshStatus()
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(LaunchHint));
        OnPropertyChanged(nameof(GameFolderText));
        OnPropertyChanged(nameof(IsGameFound));
        OnPropertyChanged(nameof(IsInstalled));
        OnPropertyChanged(nameof(CanInstall));

        RefreshBars();
    }
}
