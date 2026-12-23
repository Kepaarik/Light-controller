using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Главное окно: какой пресет играет и отличается ли от него подсветка, отмена последних изменений и плавная смена.
/// </summary>
public sealed partial class MainViewModel
{
    // Сколько изменений подряд можно отменить
    private const int MaxUndoSteps = 20;

    // Правки чаще этого, в миллисекундах, — одно движение ползунка или кольца: они отменяются вместе
    private const long EditSeriesPause = 1000;

    private readonly List<LightingState> _undoSteps = new();

    // Номер последней смены подсветки каждого устройства: по нему поток кадров узнаёт, что к новой надо перетечь плавно
    private readonly Dictionary<string, int> _transitions = new();

    // Подсветка после последнего изменения. Правка сразу попадает в настройки, поэтому прежнюю помним отдельно
    private LightingState _known = new([], null);

    private long? _lastEditAt;

    /// <summary>
    /// Пресет, который включили последним; null — ни один ещё не включали или его удалили.
    /// </summary>
    [ObservableProperty]
    private ProfileOption? _activePreset;

    /// <summary>
    /// Подсветку устройств поменяли после включения пресета, и в нём этих изменений нет.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPresetChangeShown))]
    private bool _isPresetChanged;

    /// <summary>
    /// Видно, что пресет изменён, и кнопки «Сохранить» и «Вернуть». Пока пресет настраивают, у него свои кнопки.
    /// </summary>
    public bool IsPresetChangeShown => IsPresetChanged && !IsEditingPreset;

    /// <summary>
    /// Есть что отменить.
    /// </summary>
    public bool CanUndo => _undoSteps.Count > 0;

    /// <summary>
    /// Записывает в пресет то, что сейчас играет на его устройствах.
    /// </summary>
    [RelayCommand]
    private void SavePresetChanges()
    {
        if (ActivePreset is not { } preset)
            return;

        _config.UpdateProfile(preset.Settings, preset.Settings.DeviceLighting.Select(l => l.DeviceId).ToList());
        preset.Reload();

        ShowPresetSaved(preset);
    }

    /// <summary>
    /// В пресет preset только что записали текущую подсветку: теперь играет он, без изменений.
    /// </summary>
    private void ShowPresetSaved(ProfileOption preset)
    {
        SetActiveProfile(preset);
        IsPresetChanged = false;

        RememberLighting();
        Settings.ScheduleSave();
    }

    /// <summary>
    /// Возвращает подсветку, которая сохранена в пресете.
    /// </summary>
    [RelayCommand]
    private void RevertPreset()
    {
        ApplyProfile(ActivePreset);
    }

    /// <summary>
    /// Возвращает подсветку, которая играла до последнего изменения.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        var step = _undoSteps[^1];

        _undoSteps.RemoveAt(_undoSteps.Count - 1);
        UndoCommand.NotifyCanExecuteChanged();

        // Отменили сам переход к настройке пресета: настраивать на прежней подсветке нечего
        if (EditedPreset != null && EditedPreset != step.Preset)
            StopPresetEdit();

        ApplyState(step);
        ShowChangedLighting();
        RefreshPresetChange();
    }

    /// <summary>
    /// Возвращает в настройки прежнюю подсветку и отметку прежнего пресета, если его с тех пор не удалили.
    /// </summary>
    private void ApplyState(LightingState state)
    {
        _config.ApplyProfile(new ProfileConfig { DeviceLighting = state.Lighting.ToList() });

        // Ленту могли с тех пор снять с монитора
        DropUnavailableContent();

        SetActiveProfile(state.Preset != null && Profiles.Contains(state.Preset) ? state.Preset : null);
    }

    private void ClearUndo()
    {
        _undoSteps.Clear();
        UndoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Включает пресет, не записывая прежнюю подсветку в отмену.
    /// </summary>
    private void ShowPreset(ProfileOption preset)
    {
        ApplyState(new LightingState(preset.Settings.DeviceLighting, preset));
        ShowChangedLighting();

        IsPresetChanged = false;
    }

    /// <summary>
    /// Подсветку сменили целиком: пресетом, отменой или игрой. Окно показывает её, а устройства плавно к ней перетекают.
    /// </summary>
    private void ShowChangedLighting()
    {
        foreach (var lighting in _config.DeviceLighting)
        {
            // Устройство, которого смена не коснулась, играет как играло
            if (_known.Lighting.FirstOrDefault(l => l.DeviceId == lighting.DeviceId) is { } before && !before.PlaysSameAs(lighting))
                _transitions[lighting.DeviceId] = _transitions.GetValueOrDefault(lighting.DeviceId) + 1;
        }

        // Открытая страница устройства показывает уже новое содержимое
        Lighting.Reload();

        // Строки устройств пересоздались — список слева показывает новые
        RefreshDeviceNav();

        RememberLighting();

        // Следующая правка — уже новое изменение, даже если она сразу за пресетом
        _lastEditAt = null;

        OnContentChanged();
    }

    /// <summary>
    /// Эффект или яркость устройства поменяли вручную: пресет становится изменённым, прежнюю подсветку можно вернуть.
    /// </summary>
    private void OnLightingEdited()
    {
        var now = Environment.TickCount64;

        if (_lastEditAt is not { } last || now - last > EditSeriesPause)
            AddUndoStep();

        _lastEditAt = now;

        RememberLighting();
        RefreshPresetChange();
        OnContentChanged();
    }

    private void AddUndoStep()
    {
        _undoSteps.Add(_known);

        if (_undoSteps.Count > MaxUndoSteps)
            _undoSteps.RemoveAt(0);

        UndoCommand.NotifyCanExecuteChanged();
    }

    private void RememberLighting()
    {
        _known = new LightingState(_config.DeviceLighting.Select(l => l.Clone()).ToList(), ActivePreset);
    }

    /// <summary>
    /// Отмечает пресет, который включили последним; null — такого нет.
    /// </summary>
    private void SetActiveProfile(ProfileOption? active)
    {
        ActivePreset = active;

        foreach (var profile in Profiles)
            profile.IsActive = profile == active;
    }

    /// <summary>
    /// Сверяет подсветку устройств с пресетом, который включили последним.
    /// </summary>
    private void RefreshPresetChange()
    {
        IsPresetChanged = ActivePreset?.Settings.DeviceLighting.Any(saved =>
            _config.DeviceLighting.FirstOrDefault(l => l.DeviceId == saved.DeviceId) is { } playing && !playing.PlaysSameAs(saved)) == true;
    }

    /// <summary>
    /// Что играло на устройствах и какой пресет был включён.
    /// </summary>
    private sealed record LightingState(IReadOnlyList<DeviceLightingConfig> Lighting, ProfileOption? Preset);
}
