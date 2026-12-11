using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Effects;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Сохранённый пресет подсветки на главном экране и в меню трея: название и что он включает на каждом устройстве.
/// </summary>
public sealed partial class ProfileOption : ObservableObject
{
    private readonly Func<string, ManagedDevice?> _findDevice;
    private readonly Action _changed;

    /// <summary>
    /// findDevice находит известное устройство по идентификатору; changed вызывается после каждой правки пресета.
    /// </summary>
    public ProfileOption(ProfileConfig settings, Func<string, ManagedDevice?> findDevice, Action changed)
    {
        Settings = settings;
        _findDevice = findDevice;
        _changed = changed;

        Reload();
    }

    public ProfileConfig Settings { get; }

    /// <summary>
    /// Сейчас играет этот профиль: его применили или записали в него текущую подсветку, и с тех пор её не меняли.
    /// </summary>
    [ObservableProperty]
    private bool _isActive;

    /// <summary>
    /// Название профиля; пустое не сохраняется.
    /// </summary>
    public string Name
    {
        get => Settings.Name;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim() == Settings.Name)
            {
                // Поле с пустым названием возвращается к прежнему
                OnPropertyChanged();
                return;
            }

            Settings.Name = value.Trim();
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>
    /// Название пресета правится прямо на его плитке.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenamingOnTile), nameof(IsRenamingInBanner))]
    private bool _isRenaming;

    /// <summary>
    /// Пресет сейчас настраивают: его название правится в плашке настройки слева, а не на плитке.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRenamingOnTile), nameof(IsRenamingInBanner))]
    private bool _isEdited;

    /// <summary>
    /// Поле названия видно на плитке пресета.
    /// </summary>
    public bool IsRenamingOnTile => IsRenaming && !IsEdited;

    /// <summary>
    /// Поле названия видно в плашке настройки пресета.
    /// </summary>
    public bool IsRenamingInBanner => IsRenaming && IsEdited;

    /// <summary>
    /// Открывает на плитке поле названия.
    /// </summary>
    [RelayCommand]
    private void Rename()
    {
        IsRenaming = true;
    }

    /// <summary>
    /// Устройства пресета: название, что на нём играет и с какой яркостью.
    /// </summary>
    public ObservableCollection<ProfileDeviceViewModel> Devices { get; } = new();

    /// <summary>
    /// Сколько устройств помнит профиль.
    /// </summary>
    public string DevicesText => $"Устройств: {Settings.DeviceLighting.Count}";

    /// <summary>
    /// Названия устройств пресета через запятую — подпись на карточке.
    /// </summary>
    public string DeviceNamesText => Devices.Count > 0 ? string.Join(", ", Devices.Select(d => d.Name)) : "Нет устройств";

    /// <summary>
    /// Полоса плитки пресета: цвет, который в пресете преобладает; радуга — у того, что играет, своего цвета нет.
    /// </summary>
    public Brush PresetBrush
    {
        get
        {
            Brush brush = PresetColor() is { } color
                ? new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B))
                : new LinearGradientBrush(new GradientStopCollection
                {
                    new(Color.FromRgb(0xFF, 0x4D, 0x4D), 0),
                    new(Color.FromRgb(0xFF, 0xD2, 0x3F), 0.25),
                    new(Color.FromRgb(0x3F, 0xE0, 0x7A), 0.5),
                    new(Color.FromRgb(0x3F, 0x9C, 0xFF), 0.75),
                    new(Color.FromRgb(0xB4, 0x5C, 0xFF), 1)
                }, 0);

            brush.Freeze();

            return brush;
        }
    }

    /// <summary>
    /// Самый частый главный цвет среди того, что играют устройства пресета.
    /// </summary>
    private RgbColor? PresetColor()
    {
        return Settings.DeviceLighting
            .Select(l => MainColorOf(l.Content))
            .OfType<RgbColor>()
            .GroupBy(c => c)
            .OrderByDescending(g => g.Count())
            .Select(g => (RgbColor?)g.Key)
            .FirstOrDefault();
    }

    /// <summary>
    /// Главный цвет содержимого: первый цвет эффекта, цвет музыки или встроенного эффекта одним цветом; null — своего
    /// цвета нет.
    /// </summary>
    private static RgbColor? MainColorOf(ContentConfig content)
    {
        switch (content.Kind)
        {
            case ContentKind.Effect:
                if (EffectLibrary.Find(content.EffectId) is not { } effect)
                    return null;

                var parameter = effect.Parameters.FirstOrDefault(p => p.Kind == EffectParameterKind.Color);

                return parameter == null ? null : effect.Color(EffectValues.From(content.Effects.GetValueOrDefault(effect.Id)), parameter.Key);

            case ContentKind.Music when content.Music.Colors == MusicColors.Single:
                return RgbColor.TryParse(content.Music.Color, out var music) ? music : null;

            case ContentKind.Builtin when content.Builtin.UseColor:
                return RgbColor.TryParse(content.Builtin.Color, out var builtin) ? builtin : null;

            default:
                return null;
        }
    }

    /// <summary>
    /// Что профиль включает на каждом устройстве, по строке на устройство — для подсказки в меню трея.
    /// </summary>
    public string SummaryText => string.Join(Environment.NewLine, Devices.Count > 0
        ? Devices.Select(d => $"{d.Name}: {d.ContentText}, {d.Brightness:0} %")
        : new[] { "В профиле нет устройств" });

    /// <summary>
    /// Перечитывает устройства из настроек пресета: в него записали текущую подсветку или устройства нашлись или пропали.
    /// </summary>
    public void Reload()
    {
        Devices.Clear();

        foreach (var lighting in Settings.DeviceLighting)
            Devices.Add(new ProfileDeviceViewModel(lighting, _findDevice(lighting.DeviceId), OnDeviceChanged, Remove));

        OnPropertyChanged(nameof(DevicesText));
        OnPropertyChanged(nameof(DeviceNamesText));
        OnPropertyChanged(nameof(PresetBrush));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void OnDeviceChanged()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(PresetBrush));
        _changed();
    }

    private void Remove(ProfileDeviceViewModel device)
    {
        Settings.DeviceLighting.Remove(device.Lighting);
        Devices.Remove(device);

        OnPropertyChanged(nameof(DevicesText));
        OnPropertyChanged(nameof(DeviceNamesText));
        OnPropertyChanged(nameof(PresetBrush));
        OnPropertyChanged(nameof(SummaryText));
        _changed();
    }

    public override string ToString() => Name;
}
