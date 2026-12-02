using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;
using LightSpace.Engine;
using LightSpace.Engine.Output;

namespace LightSpace.App.ViewModels;

/// <summary>
/// ВРЕМЕННАЯ вкладка журнала «Тест диодов»: проверка, умеет ли лента зажигать отдельные светодиоды. Пока идёт тест,
/// эффект на выбранной ленте приостановлен; «Закончить тест» возвращает его.
/// </summary>
public sealed partial class LedTestViewModel : ObservableObject
{
    // Сколько светодиодов считать у ленты, которая не сообщила их число
    private const int FallbackLedCount = 60;

    // Шаг бегущего огонька
    private static readonly TimeSpan ChaseInterval = TimeSpan.FromMilliseconds(120);

    private readonly DeviceManager _manager;
    private readonly DispatcherTimer _chaseTimer;

    // Лента, на которой сейчас идёт тест; null — теста нет
    private ManagedDevice? _testing;

    public LedTestViewModel(DeviceManager manager)
    {
        _manager = manager;
        _chaseTimer = new DispatcherTimer { Interval = ChaseInterval };
        _chaseTimer.Tick += (_, _) => StepChase();

        _manager.DevicesChanged += (_, _) => RefreshDevices();

        RefreshDevices();
    }

    /// <summary>
    /// Подключённые устройства.
    /// </summary>
    public ObservableCollection<ManagedDevice> Devices { get; } = new();

    [ObservableProperty]
    private ManagedDevice? _selectedDevice;

    /// <summary>
    /// Номер светодиода с нуля.
    /// </summary>
    [ObservableProperty]
    private double _ledIndex;

    [ObservableProperty]
    private double _brightness = 100;

    /// <summary>
    /// Что видно про выбранную ленту: протокол, адрес, число светодиодов и умеет ли она цвет каждого из них.
    /// </summary>
    public string InfoText
    {
        get
        {
            if (SelectedDevice is not { } device)
                return "Выберите подключённое устройство.";

            var capabilities = device.Capabilities;
            var leds = capabilities?.LedCount ?? 0;
            var verdict = leds > 0
                ? "Адресная: каждому светодиоду можно задать свой цвет — проверьте кнопками ниже."
                : $"Не адресная: протокол «{device.Protocol}» в приложении задаёт цвет только всей ленте сразу. Кнопки ниже "
                  + "покажут это: лента засветится средним цветом кадра.";

            return $"Протокол: {device.Protocol} · адрес: {device.Address} · светодиодов сообщено: {leds} · "
                + $"кадров в секунду до {capabilities?.MaxFramesPerSecond ?? 0}\n{verdict}";
        }
    }

    /// <summary>
    /// Сколько светодиодов у ленты для теста: сообщённое ею число, иначе 60.
    /// </summary>
    public int LedCount => SelectedDevice?.Capabilities?.LedCount is > 0 and var count ? count : FallbackLedCount;

    public double MaxLedIndex => LedCount - 1;

    public bool IsTesting => _testing != null;

    partial void OnSelectedDeviceChanged(ManagedDevice? value)
    {
        Stop();

        LedIndex = 0;

        OnPropertyChanged(nameof(InfoText));
        OnPropertyChanged(nameof(LedCount));
        OnPropertyChanged(nameof(MaxLedIndex));
    }

    partial void OnLedIndexChanged(double value)
    {
        // Ползунок двигают во время теста — сразу видно, какой светодиод загорелся
        if (IsTesting && !_chaseTimer.IsEnabled)
            ShowOne((int)value, RgbColor.White);
    }

    /// <summary>
    /// Зажигает белым только светодиод с выбранным номером.
    /// </summary>
    [RelayCommand]
    private void LightOne()
    {
        _chaseTimer.Stop();
        ShowOne((int)LedIndex, RgbColor.White);
    }

    /// <summary>
    /// Огонёк бежит по ленте от первого светодиода к последнему.
    /// </summary>
    [RelayCommand]
    private void Chase()
    {
        if (!Begin())
            return;

        LedIndex = 0;
        _chaseTimer.Start();
        Log($"бегущий огонёк по {LedCount} светодиодам");
    }

    /// <summary>
    /// Первая треть ленты красная, вторая зелёная, третья синяя: видно и адресность, и порядок цветов в ленте.
    /// </summary>
    [RelayCommand]
    private void Thirds()
    {
        _chaseTimer.Stop();

        var colors = new RgbColor[LedCount];

        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = (i * 3 / colors.Length) switch
            {
                0 => new RgbColor(255, 0, 0),
                1 => new RgbColor(0, 255, 0),
                _ => new RgbColor(0, 0, 255)
            };
        }

        Send(colors, "треть красная, треть зелёная, треть синяя");
    }

    /// <summary>
    /// Каждый второй светодиод белый, остальные погашены.
    /// </summary>
    [RelayCommand]
    private void EveryOther()
    {
        _chaseTimer.Stop();

        var colors = Enumerable.Range(0, LedCount).Select(i => i % 2 == 0 ? RgbColor.White : RgbColor.Black).ToArray();

        Send(colors, "каждый второй светодиод белый");
    }

    /// <summary>
    /// Гасит все светодиоды.
    /// </summary>
    [RelayCommand]
    private void AllOff()
    {
        _chaseTimer.Stop();
        Send(new RgbColor[LedCount], "всё погашено");
    }

    /// <summary>
    /// Заканчивает тест: на ленте снова то, что на ней играло.
    /// </summary>
    [RelayCommand]
    public void Stop()
    {
        _chaseTimer.Stop();

        if (_testing is { } device)
        {
            try
            {
                device.Output?.EndTest();
            }
            catch (ObjectDisposedException)
            {
                // Устройство отключилось во время теста — возвращать нечего
            }
        }

        _testing = null;
        OnPropertyChanged(nameof(IsTesting));
    }

    private void StepChase()
    {
        var next = ((int)LedIndex + 1) % LedCount;

        LedIndex = next;
        ShowOne(next, RgbColor.White, isQuiet: true);
    }

    private void ShowOne(int index, RgbColor color, bool isQuiet = false)
    {
        var colors = new RgbColor[LedCount];

        colors[Math.Clamp(index, 0, colors.Length - 1)] = color;

        Send(colors, isQuiet ? null : $"горит только светодиод №{index}");
    }

    private void Send(RgbColor[] colors, string? description)
    {
        if (!Begin() || _testing?.Output is not { } output)
            return;

        try
        {
            output.SubmitTest(OutputFrame.PerLed(colors, (int)Brightness));
        }
        catch (ObjectDisposedException)
        {
            Stop();
            return;
        }

        if (description != null)
            Log(description);
    }

    /// <summary>
    /// Начинает тест на выбранной ленте; false — устройства нет или оно не подключено.
    /// </summary>
    private bool Begin()
    {
        if (SelectedDevice is not { Output: { } output } device)
            return false;

        if (_testing == device)
            return true;

        Stop();

        output.BeginTest();
        _testing = device;
        OnPropertyChanged(nameof(IsTesting));

        return true;
    }

    private void Log(string message)
    {
        _testing?.Output?.Device.WriteLog($"«{_testing.Name}»: тест диодов — {message}, яркость {(int)Brightness} %");
    }

    private void RefreshDevices()
    {
        var selected = SelectedDevice?.Id;
        var connected = _manager.Devices.Where(d => d.Output != null).ToList();

        // Список не трогается, если состав тот же: пересборка сбросила бы выбор и оборвала тест
        if (connected.SequenceEqual(Devices))
        {
            OnPropertyChanged(nameof(InfoText));
            return;
        }

        Devices.Clear();

        foreach (var device in connected)
            Devices.Add(device);

        // Лента пропала во время теста — тест закончен
        if (_testing != null && !Devices.Contains(_testing))
            Stop();

        SelectedDevice = Devices.FirstOrDefault(d => d.Id == selected) ?? Devices.FirstOrDefault();
        OnPropertyChanged(nameof(InfoText));
    }
}
