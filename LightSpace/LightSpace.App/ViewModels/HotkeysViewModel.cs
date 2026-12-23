using CommunityToolkit.Mvvm.ComponentModel;
using LightSpace.App.Services;
using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Действие, которому назначают сочетание клавиш.
/// </summary>
public sealed partial class HotkeyRow : ObservableObject
{
    private readonly Action<string> _save;
    private readonly Action _changed;

    private string _keys;

    /// <summary>
    /// Сочетание занято, и действие по нему не сработает.
    /// </summary>
    [ObservableProperty]
    private bool _isTaken;

    /// <summary>
    /// save записывает сочетание в настройки; pressed выполняет действие; canRepeat — действие повторяется, пока клавиши держат.
    /// </summary>
    public HotkeyRow(string title, string keys, Action<string> save, Action pressed, bool canRepeat, Action changed)
    {
        Title = title;
        Pressed = pressed;
        CanRepeat = canRepeat;
        _keys = keys;
        _save = save;
        _changed = changed;
    }

    public string Title { get; }

    public Action Pressed { get; }

    public bool CanRepeat { get; }

    /// <summary>
    /// Сочетание текстом, например «Ctrl+Alt+Home»; пусто — не назначено.
    /// </summary>
    public string Keys
    {
        get => _keys;
        set
        {
            if (!SetProperty(ref _keys, value ?? ""))
                return;

            _save(_keys);
            _changed();
        }
    }
}

/// <summary>
/// Горячие клавиши в настройках: общий выключатель и сочетание для каждого действия.
/// </summary>
public sealed class HotkeysViewModel : ObservableObject
{
    private readonly HotkeysConfig _config;
    private readonly Action _changed;

    // Клавиши Windows отдаёт только работающему приложению: до Attach сочетания лишь показываются
    private GlobalHotkeys? _keys;

    /// <summary>
    /// changed вызывается после каждой правки; changeBrightness меняет общую яркость на столько процентов.
    /// </summary>
    public HotkeysViewModel(HotkeysConfig config, Action changed, Action toggleLighting, Action nextPreset, Action<int> changeBrightness)
    {
        _config = config;
        _changed = changed;

        Rows =
        [
            new("Выключить или включить всё", config.ToggleLighting, k => config.ToggleLighting = k, toggleLighting, false, OnEdited),
            new("Следующий пресет", config.NextPreset, k => config.NextPreset = k, nextPreset, false, OnEdited),
            new("Ярче", config.BrightnessUp, k => config.BrightnessUp = k, () => changeBrightness(10), true, OnEdited),
            new("Темнее", config.BrightnessDown, k => config.BrightnessDown = k, () => changeBrightness(-10), true, OnEdited)
        ];
    }

    public IReadOnlyList<HotkeyRow> Rows { get; }

    public bool IsEnabled
    {
        get => _config.IsEnabled;
        set
        {
            if (value == _config.IsEnabled)
                return;

            _config.IsEnabled = value;
            OnPropertyChanged();
            OnEdited();
        }
    }

    /// <summary>
    /// Начинает слушать клавиши через keys.
    /// </summary>
    public void Attach(GlobalHotkeys keys)
    {
        _keys = keys;
        Register();
    }

    private void OnEdited()
    {
        Register();
        _changed();
    }

    private void Register()
    {
        if (_keys == null)
            return;

        _keys.Clear();

        foreach (var row in Rows)
            row.IsTaken = IsEnabled && Hotkey.TryParse(row.Keys, out var hotkey) && !_keys.Register(hotkey, row.CanRepeat, row.Pressed);
    }
}
