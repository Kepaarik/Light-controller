using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Через сколько выключить подсветку.
/// </summary>
public sealed record SleepTimerOption(string Title, TimeSpan Delay);

/// <summary>
/// Таймер выключения: через выбранное время вся подсветка гаснет.
/// </summary>
public sealed partial class SleepTimerViewModel : ObservableObject
{
    /// <summary>
    /// Когда подсветка выключится; null — таймер не идёт.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(StatusText))]
    private DateTime? _endsAt;

    public IReadOnlyList<SleepTimerOption> Options { get; } =
    [
        new("15 мин", TimeSpan.FromMinutes(15)),
        new("30 мин", TimeSpan.FromMinutes(30)),
        new("1 ч", TimeSpan.FromHours(1)),
        new("2 ч", TimeSpan.FromHours(2))
    ];

    public bool IsRunning => EndsAt != null;

    public string StatusText => EndsAt is { } time ? $"Выключится в {time:HH:mm}" : "Выключить через";

    [RelayCommand]
    private void Start(SleepTimerOption? option)
    {
        if (option != null)
            EndsAt = DateTime.Now + option.Delay;
    }

    [RelayCommand]
    private void Cancel()
    {
        EndsAt = null;
    }

    /// <summary>
    /// Время вышло: таймер останавливается.
    /// </summary>
    /// <returns>true — подсветку пора выключить.</returns>
    public bool TakeDue(DateTime now)
    {
        if (EndsAt is not { } time || time > now)
            return false;

        EndsAt = null;

        return true;
    }
}
