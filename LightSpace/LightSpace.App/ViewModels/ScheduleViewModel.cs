using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Что происходит по расписанию: включается пресет или, если пресета нет, выключается вся подсветка.
/// </summary>
public sealed record ScheduleAction(ProfileOption? Preset)
{
    public string Title => Preset?.Name ?? "Выключить всё";

    public override string ToString() => Title;
}

/// <summary>
/// Строка расписания: время, действие и выключатель.
/// </summary>
public sealed class ScheduleEntryViewModel : ObservableObject
{
    private readonly Action _changed;

    private ScheduleAction _action;

    public ScheduleEntryViewModel(ScheduleEntryConfig settings, ScheduleAction action, Action changed)
    {
        Settings = settings;
        _action = action;
        _changed = changed;
    }

    public ScheduleEntryConfig Settings { get; }

    public TimeOnly Time => ScheduleEntryConfig.TryParseTime(Settings.Time, out var time) ? time : default;

    /// <summary>
    /// Время в поле ввода; текст, который не похож на время, не сохраняется.
    /// </summary>
    public string TimeText
    {
        get => Settings.Time;
        set
        {
            if (ScheduleEntryConfig.TryParseTime(value, out var time) && time != Time)
            {
                Settings.Time = ScheduleEntryConfig.FormatTime(time);
                _changed();
            }

            // Поле показывает сохранённое время и после «9.30», и после опечатки
            OnPropertyChanged();
        }
    }

    public ScheduleAction Action
    {
        get => _action;
        set
        {
            if (value == null || value == _action)
                return;

            _action = value;
            Settings.ProfileId = value.Preset?.Settings.Id;

            OnPropertyChanged();
            _changed();
        }
    }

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
}

/// <summary>
/// Расписание в настройках: каждый день в заданное время включается пресет или выключается свет.
/// </summary>
public sealed partial class ScheduleViewModel : ObservableObject
{
    // Выключение, которое компьютер проспал, позже уже не нужно: утром оно погасило бы свет при первом же включении
    private static readonly TimeSpan MaxTurnOffDelay = TimeSpan.FromMinutes(5);

    private readonly AppConfig _config;
    private readonly ObservableCollection<ProfileOption> _presets;
    private readonly Action _changed;

    /// <summary>
    /// changed вызывается после каждой правки расписания.
    /// </summary>
    public ScheduleViewModel(AppConfig config, ObservableCollection<ProfileOption> presets, Action changed)
    {
        _config = config;
        _presets = presets;
        _changed = changed;

        foreach (var entry in config.Schedule)
            Items.Add(NewItem(entry));

        RefreshActions();
        _presets.CollectionChanged += (_, _) => RefreshActions();
    }

    public ObservableCollection<ScheduleEntryViewModel> Items { get; } = new();

    /// <summary>
    /// Действия, из которых выбирают: пресеты и выключение.
    /// </summary>
    public ObservableCollection<ScheduleAction> Actions { get; } = new();

    [RelayCommand]
    private void Add()
    {
        var entry = new ScheduleEntryConfig { ProfileId = _presets.FirstOrDefault()?.Settings.Id };

        _config.Schedule.Add(entry);
        Items.Add(NewItem(entry));
        _changed();
    }

    [RelayCommand]
    private void Remove(ScheduleEntryViewModel? item)
    {
        if (item == null)
            return;

        _config.Schedule.Remove(item.Settings);
        Items.Remove(item);
        _changed();
    }

    /// <summary>
    /// Пресет удалён: строки с ним пропадают, иначе вместо него выключался бы свет.
    /// </summary>
    public void ProfileDeleted(string profileId)
    {
        foreach (var item in Items.Where(i => i.Settings.ProfileId == profileId).ToList())
            Remove(item);
    }

    /// <summary>
    /// Отмечает, что расписание проверено на момент now.
    /// </summary>
    /// <returns>
    /// Последнее сегодняшнее действие, время которого пришло после прошлой проверки, в том числе пока приложение не работало
    /// или компьютер спал; null — делать нечего.
    /// </returns>
    public ScheduleAction? TakeDue(DateTime now)
    {
        var since = _config.ScheduleCheckedAt ?? now;
        _config.ScheduleCheckedAt = now;

        return Items
            .Where(i => i.IsEnabled)
            .Select(i => (i.Action, At: now.Date + i.Time.ToTimeSpan()))
            .Where(d => d.At > since && d.At <= now)
            .Where(d => d.Action.Preset != null || now - d.At <= MaxTurnOffDelay)
            .OrderBy(d => d.At)
            .LastOrDefault()
            .Action;
    }

    private ScheduleEntryViewModel NewItem(ScheduleEntryConfig entry)
    {
        return new ScheduleEntryViewModel(entry, new ScheduleAction(_presets.FirstOrDefault(p => p.Settings.Id == entry.ProfileId)), _changed);
    }

    private void RefreshActions()
    {
        Actions.Clear();

        foreach (var preset in _presets)
            Actions.Add(new ScheduleAction(preset));

        Actions.Add(new ScheduleAction((ProfileOption?)null));
    }
}
