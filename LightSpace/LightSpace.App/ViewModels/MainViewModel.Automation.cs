using CommunityToolkit.Mvvm.Input;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Главное окно: то, что меняет свет без окна, — горячие клавиши, таймер выключения и расписание.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// Таймер «выключить через»: он один для меню трея, настроек и главного окна.
    /// </summary>
    public SleepTimerViewModel SleepTimer { get; } = new();

    public ScheduleViewModel Schedule { get; }

    public HotkeysViewModel Hotkeys { get; }

    /// <summary>
    /// Включает следующий пресет по кругу; если свет был погашен, он загорается.
    /// </summary>
    [RelayCommand]
    private void NextPreset()
    {
        if (Profiles.Count == 0)
            return;

        // Пресета ещё не включали — индекс -1, и первым будет первый
        var index = ActivePreset == null ? -1 : Profiles.IndexOf(ActivePreset);

        ApplyProfile(Profiles[(index + 1) % Profiles.Count]);
        TurnLightOn();
    }

    /// <summary>
    /// Выполняет то, чьё время пришло к моменту now: таймер выключения и расписание.
    /// </summary>
    public void CheckClock(DateTime now)
    {
        if (SleepTimer.TakeDue(now))
            Settings.LightingEnabled = false;

        if (Schedule.TakeDue(now) is not { } action)
            return;

        if (action.Preset is not { } preset)
        {
            Settings.LightingEnabled = false;
            return;
        }

        if (_beforeGame is { } before)
            PlayAfterGame(preset, before);
        else
            ApplyProfile(preset);

        TurnLightOn();
    }

    private void TurnLightOn()
    {
        if (IsLightingOff)
            ToggleLighting();
    }
}
