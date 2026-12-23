using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Запущенная программа, которую можно добавить в игры.
/// </summary>
public sealed record RunningProgram(string ProcessName, string Title)
{
    public override string ToString() => Title;
}

/// <summary>
/// Игра или другая программа в разделе «Игры»: пока она запущена, играет её пресет.
/// </summary>
public sealed partial class ProgramViewModel : ObservableObject
{
    private readonly Action _changed;

    private ProfileOption? _preset;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isRunning;

    public ProgramViewModel(ProgramConfig settings, ProfileOption? preset, Action changed)
    {
        Settings = settings;
        _preset = preset;
        _changed = changed;
    }

    public ProgramConfig Settings { get; }

    public string Title => Settings.Title;

    public string StatusText => IsRunning ? "Запущена" : "Не запущена";

    public bool IsEnabled
    {
        get => Settings.IsEnabled;
        set
        {
            if (value == Settings.IsEnabled)
                return;

            Settings.IsEnabled = value;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>
    /// Пресет, который играет, пока программа запущена; null — не выбран.
    /// </summary>
    public ProfileOption? Preset
    {
        get => _preset;
        set
        {
            if (!SetProperty(ref _preset, value))
                return;

            Settings.ProfileId = value?.Settings.Id;
            _changed();
        }
    }
}

/// <summary>
/// Раздел «Игры»: Dota 2 и программы, у которых своя подсветка.
/// </summary>
public sealed partial class GamesViewModel : ObservableObject, IDisposable
{
    // Как часто проверяется, какие программы запущены
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);

    private readonly AppConfig _config;
    private readonly Action _settingsChanged;
    private readonly Action _presetChanged;
    private readonly DispatcherTimer _timer;

    /// <summary>
    /// Открытая игра: Dota 2 или программа.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDotaOpen), nameof(OpenedProgram))]
    private object? _selected;

    /// <summary>
    /// settingsChanged вызывается после каждой правки списка; presetChanged — когда могла смениться запущенная программа
    /// или её пресет.
    /// </summary>
    public GamesViewModel(AppConfig config, DotaViewModel dota, ObservableCollection<ProfileOption> presets, Action settingsChanged,
        Action presetChanged)
    {
        _config = config;
        Dota = dota;
        _settingsChanged = settingsChanged;
        _presetChanged = presetChanged;

        Presets = presets;
        Items.Add(dota);

        foreach (var program in config.Programs)
            Items.Add(NewItem(program));

        _selected = dota;

        _timer = new DispatcherTimer { Interval = CheckInterval };
        _timer.Tick += (_, _) => CheckRunning();
    }

    public DotaViewModel Dota { get; }

    /// <summary>
    /// Dota 2, под ней программы в порядке важности: из нескольких запущенных играет пресет той, что выше.
    /// </summary>
    public ObservableCollection<object> Items { get; } = new();

    public ObservableCollection<ProfileOption> Presets { get; }

    /// <summary>
    /// Программы с окном, запущенные сейчас: из них выбирают, что добавить.
    /// </summary>
    public ObservableCollection<RunningProgram> Running { get; } = new();

    public bool IsDotaOpen => Selected is DotaViewModel;

    /// <summary>
    /// Открытая программа; null — открыта Dota 2.
    /// </summary>
    public ProgramViewModel? OpenedProgram => Selected as ProgramViewModel;

    /// <summary>
    /// Пресет запущенной программы; null — ни одна программа с пресетом не запущена.
    /// </summary>
    public ProfileOption? RunningPreset => Programs.FirstOrDefault(p => p is { IsEnabled: true, IsRunning: true, Preset: not null })?.Preset;

    /// <summary>
    /// Программа, выбранная из запущенных: сразу попадает в список, а выбор снова пуст.
    /// </summary>
    public RunningProgram? ProgramToAdd
    {
        get => null;
        set
        {
            if (value != null)
                Add(value);

            OnPropertyChanged();
        }
    }

    private IEnumerable<ProgramViewModel> Programs => Items.OfType<ProgramViewModel>();

    /// <summary>
    /// Начинает следить, какие программы запущены.
    /// </summary>
    public void Start()
    {
        CheckRunning();
        _timer.Start();
    }

    /// <summary>
    /// Отмечает программы, чьи процессы сейчас запущены. running — имена процессов без .exe, без учёта регистра.
    /// </summary>
    public void Check(IReadOnlySet<string> running)
    {
        foreach (var program in Programs)
            program.IsRunning = running.Contains(program.Settings.ProcessName);

        _presetChanged();
    }

    /// <summary>
    /// Пресет удалён: у программ с ним выбор снимается.
    /// </summary>
    public void ProfileDeleted(string profileId)
    {
        foreach (var program in Programs.Where(p => p.Settings.ProfileId == profileId))
            program.Preset = null;
    }

    public void Dispose()
    {
        _timer.Stop();
    }

    /// <summary>
    /// Добавляет программу и открывает её; уже добавленную просто открывает.
    /// </summary>
    private void Add(RunningProgram program)
    {
        // У Dota 2 своя подсветка матча
        if (string.Equals(program.ProcessName, DotaViewModel.GameProcessName, StringComparison.OrdinalIgnoreCase))
        {
            Selected = Dota;
            return;
        }

        var item = Programs.FirstOrDefault(p => string.Equals(p.Settings.ProcessName, program.ProcessName, StringComparison.OrdinalIgnoreCase));

        if (item == null)
        {
            var settings = new ProgramConfig { ProcessName = program.ProcessName, Title = program.Title };

            item = NewItem(settings);

            _config.Programs.Add(settings);
            Items.Add(item);
            _settingsChanged();

            // Программу выбрали из запущенных: она сразу отмечена запущенной
            CheckRunning();
        }

        Selected = item;
    }

    [RelayCommand]
    private void AddFile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Игра или программа", Filter = "Программы (*.exe)|*.exe" };

        if (dialog.ShowDialog() != true)
            return;

        var name = Path.GetFileNameWithoutExtension(dialog.FileName);
        var description = FileVersionInfo.GetVersionInfo(dialog.FileName).FileDescription;

        Add(new RunningProgram(name, string.IsNullOrWhiteSpace(description) ? name : description.Trim()));
    }

    /// <summary>
    /// Убирает программу из списка; если она запущена, возвращается прежняя подсветка.
    /// </summary>
    [RelayCommand]
    private void Remove(ProgramViewModel? program)
    {
        if (program == null)
            return;

        _config.Programs.Remove(program.Settings);
        Items.Remove(program);
        Selected = Dota;

        OnProgramEdited();
    }

    /// <summary>
    /// Перечитывает запущенные программы, чтобы выбрать из свежего списка.
    /// </summary>
    [RelayCommand]
    private void RefreshRunning()
    {
        Running.Clear();

        foreach (var program in FindWithWindow().DistinctBy(p => p.ProcessName).OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase))
            Running.Add(program);
    }

    private ProgramViewModel NewItem(ProgramConfig settings)
    {
        return new ProgramViewModel(settings, Presets.FirstOrDefault(p => p.Settings.Id == settings.ProfileId), OnProgramEdited);
    }

    private void OnProgramEdited()
    {
        _settingsChanged();
        _presetChanged();
    }

    private void CheckRunning()
    {
        if (!Programs.Any())
            return;

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in Process.GetProcesses())
        {
            using (process)
                names.Add(process.ProcessName);
        }

        Check(names);
    }

    private static IEnumerable<RunningProgram> FindWithWindow()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                // Без окна работают службы и фоновые программы — выбирать среди них нечего
                if (process.Id != Environment.ProcessId && process.MainWindowHandle != IntPtr.Zero)
                    yield return new RunningProgram(process.ProcessName, TitleOf(process));
            }
        }
    }

    private static string TitleOf(Process process)
    {
        try
        {
            if (process.MainModule?.FileVersionInfo.FileDescription is { } description && !string.IsNullOrWhiteSpace(description))
                return description.Trim();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            // Игры с античитом не пускают к своему файлу, а программа могла и закрыться — останется имя процесса
        }

        return process.ProcessName;
    }
}
