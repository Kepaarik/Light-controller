using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using LightSpace.App.Services;
using LightSpace.App.ViewModels;
using LightSpace.Core.Config;
using Microsoft.Win32;

namespace LightSpace.App;

/// <summary>
/// Приложение Light Space: живёт в трее, окно открывается по требованию.
/// </summary>
public partial class App : Application
{
    // Сколько ждать перед сном, чтобы устройства успели получить команду выключения
    private static readonly TimeSpan SleepDelay = TimeSpan.FromSeconds(1);

    // Как часто проверяются таймер выключения и расписание
    private static readonly TimeSpan ClockInterval = TimeSpan.FromSeconds(5);

    private const string ShowSignalName = @"Local\LightSpace.ShowWindow";

    // Приложение запустило само себя с новыми настройками: прежний экземпляр ещё закрывается
    private const string RestartArgument = "--restarted";
    private static readonly TimeSpan RestartTimeout = TimeSpan.FromSeconds(20);

    private AppConfig _config = new();
    private MainViewModel? _viewModel;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private GlobalHotkeys? _hotkeys;
    private DispatcherTimer? _clock;

    // Настройки из файла, с которыми приложение перезапускается; null — обычный выход
    private AppConfig? _importedConfig;

    // Общий для всех экземпляров сигнал «показать окно»; у кого он появился первым, тот и работает
    private EventWaitHandle? _showSignal;

    // Выход из приложения уже начался
    private bool _isExiting;

    // В каком виде показать окно из трея: обычным или развёрнутым, как было до сворачивания
    private WindowState _restoreState = WindowState.Normal;

    private void OnStartup(object sender, StartupEventArgs e)
    {
        // Два экземпляра отбирали бы друг у друга устройства и затирали бы друг другу настройки
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName, out var isFirst);

        var waited = Stopwatch.StartNew();

        while (!isFirst && e.Args.Contains(RestartArgument) && waited.Elapsed < RestartTimeout)
        {
            // Свой сигнал отпускаем: иначе он сам не дал бы понять, что прежний экземпляр закрылся
            _showSignal.Dispose();
            Thread.Sleep(200);

            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName, out isFirst);
        }

        if (!isFirst)
        {
            // Приложение уже запущено, например автозапуском в трей: открываем его окно и выходим
            if (!e.Args.Contains(StartupRegistration.TrayArgument))
                _showSignal.Set();

            Shutdown();
            return;
        }

        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);

        // Журнал — первым: предупреждения при загрузке настроек и поиске устройств тоже попадут в файл
        FileLog.Start();

        // Необработанные ошибки попадают в журнал: приложение живёт в трее, и без журнала их не увидеть
        DispatcherUnhandledException += (_, args) => LogCrash("в потоке окна", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => LogCrash("в фоновом потоке", args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogCrash("в фоновой задаче", args.Exception);
            args.SetObserved();
        };

        _config = ConfigStore.Load();

        // Путь к exe мог поменяться с прошлого запуска — запись автозапуска обновляем
        if (_config.StartWithWindows)
            StartupRegistration.Apply(true);

        _viewModel = new MainViewModel(_config);
        _window = new MainWindow(_viewModel);
        _window.Closing += OnWindowClosing;
        _window.StateChanged += OnWindowStateChanged;

        _tray = new TrayIcon(_viewModel, ShowWindow, ExitApplication);

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;

        _hotkeys = new GlobalHotkeys();
        _viewModel.Hotkeys.Attach(_hotkeys);

        _viewModel.Settings.Imported += OnSettingsImported;
        _viewModel.Games.Start();

        // Таймер выключения и расписание; первая проверка сразу — время пресета могло пройти, пока приложение не работало
        _clock = new DispatcherTimer { Interval = ClockInterval };
        _clock.Tick += (_, _) => _viewModel.CheckClock(DateTime.Now);
        _viewModel.CheckClock(DateTime.Now);
        _clock.Start();

        // Устройства ищем сразу при запуске: найденные сразу показывают текущий эффект, даже если окно не открывали
        _viewModel.Devices.FindCommand.Execute(null);

        // Новая версия на GitHub — проверка в фоне, без сети просто ничего не покажет
        _ = _viewModel.Settings.CheckForUpdatesAsync();

        // При автозапуске окно не показываем: приложение сразу уходит в трей
        if (!e.Args.Contains(StartupRegistration.TrayArgument))
            ShowWindow();
    }

    private void OnExit(object sender, ExitEventArgs e)
    {
        // Событие статическое: без отписки оно держало бы приложение в памяти
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _clock?.Stop();
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _viewModel?.Shutdown();

        if (_importedConfig == null)
        {
            _viewModel?.Settings.SaveNow();
        }
        else
        {
            ConfigStore.Save(_importedConfig);
            StartupRegistration.Apply(_importedConfig.StartWithWindows);
        }

        // Без этой строки после запуска в журнале — приложение не вышло само, а упало
        Trace.WriteLine($"Light Space {UpdateCheck.Current}: выход");

        FileLog.Stop();

        // Новый экземпляр сам дождётся, пока этот закроется
        if (_importedConfig != null && Environment.ProcessPath is { } path)
            Process.Start(path, RestartArgument);
    }

    /// <summary>
    /// Настройки загружены из файла: приложение закрывается и запускается заново уже с ними.
    /// </summary>
    private void OnSettingsImported(AppConfig config)
    {
        _importedConfig = config;
        ExitApplication();
    }

    private static void LogCrash(string where, object error)
    {
        Trace.WriteLine($"Light Space: необработанная ошибка {where}: {error}");
    }

    /// <summary>
    /// Перед сном гасит свет на всех устройствах, после пробуждения возвращает его.
    /// </summary>
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is not (PowerModes.Suspend or PowerModes.Resume))
            return;

        var isAsleep = e.Mode == PowerModes.Suspend;

        Dispatcher.Invoke(() =>
        {
            _viewModel?.SetAsleep(isAsleep);

            // После сна Bluetooth и сеть часто отпускают устройства — пропавшие ищем сразу, а не через несколько минут
            if (!isAsleep)
                _viewModel?.Devices.ReconnectSoon();
        });

        // Windows не усыпляет компьютер, пока обработчик не вернулся, — даём выводам отправить команду выключения
        if (isAsleep)
            Thread.Sleep(SleepDelay);
    }

    /// <summary>
    /// Пока Windows заблокирована, свет погашен; после входа возвращается.
    /// </summary>
    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock))
            return;

        Dispatcher.BeginInvoke(() => _viewModel?.SetLocked(e.Reason == SessionSwitchReason.SessionLock));
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_isExiting)
            return;

        // Окно уже закрывается само; повторный Close изнутри Closing недопустим, поэтому выходим следом
        _isExiting = true;
        Dispatcher.InvokeAsync(() => Shutdown());
    }

    /// <summary>
    /// Свёрнутое окно уходит в трей; развёрнутое или обычное запоминается, чтобы из трея вернуться в нём же.
    /// </summary>
    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_window is null)
            return;

        if (_window.WindowState != WindowState.Minimized)
        {
            _restoreState = _window.WindowState;
            return;
        }

        _window.Hide();
    }

    private void ShowWindow()
    {
        if (_window is null)
            return;

        _window.Show();

        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = _restoreState;

        _window.Activate();
    }

    private void ExitApplication()
    {
        if (_isExiting)
            return;

        _isExiting = true;
        _window?.Close();
        Shutdown();
    }
}
