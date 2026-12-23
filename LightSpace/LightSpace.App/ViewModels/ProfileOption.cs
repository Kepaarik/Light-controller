using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Effects;
using LightSpace.Engine.Space;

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
    /// Сколько устройств в пресете — подпись на карточке; сами названия — в подсказке.
    /// </summary>
    public string DeviceCountText => Devices.Count > 0 ? DeviceWords.Count(Devices.Count) : "Нет устройств";

    /// <summary>
    /// Полоса карточки пресета: по отрезку на устройство, в каждом — цвета, которые на нём играют.
    /// </summary>
    public Brush PresetBrush
    {
        get
        {
            var stops = new GradientStopCollection();
            var count = Settings.DeviceLighting.Count;

            for (var i = 0; i < count; i++)
            {
                var colors = ColorsOf(Settings.DeviceLighting[i]);

                for (var c = 0; c < colors.Count; c++)
                {
                    var offset = (i + (double)c / (colors.Count - 1)) / count;

                    stops.Add(new GradientStop(Color.FromRgb(colors[c].R, colors[c].G, colors[c].B), offset));
                }
            }

            var brush = new LinearGradientBrush(stops, 0);
            brush.Freeze();

            return brush;
        }
    }

    /// <summary>
    /// Цвета вдоль отрезка устройства, не меньше двух: кадр его эффекта, цвет музыки или встроенного эффекта; радуга — у музыки
    /// без своего цвета, серый — цвета заранее неизвестны.
    /// </summary>
    private static IReadOnlyList<RgbColor> ColorsOf(DeviceLightingConfig lighting)
    {
        var content = lighting.Content;

        switch (content.Kind)
        {
            case ContentKind.Effect:
                var effect = EffectLibrary.FindOrSolid(content.EffectId);
                var values = EffectValues.From(content.Effects.GetValueOrDefault(effect.Id));
                var strip = DeviceGeometry.Strip(lighting.DeviceId, 8);

                // Мигающий эффект в один миг может быть тёмным: берётся самый светлый кадр из нескольких
                return Enumerable.Range(1, 6)
                    .Select(i => EffectRenderer.Render(effect, values, strip, i * 0.7))
                    .MaxBy(frame => frame.Sum(color => color.R + color.G + color.B))!;

            case ContentKind.Music when content.Music.Colors != MusicColors.Single:
                return Enumerable.Range(0, 7).Select(i => RgbColor.FromHsv(i * 50, 0.7, 1)).ToArray();

            case ContentKind.Music when RgbColor.TryParse(content.Music.Color, out var music):
                return [music, music];

            case ContentKind.Builtin when content.Builtin.UseColor && RgbColor.TryParse(content.Builtin.Color, out var builtin):
                return [builtin, builtin];

            default:
                return [UnknownColor, UnknownColor];
        }
    }

    private static readonly RgbColor UnknownColor = new(0x6E, 0x6E, 0x76);

    /// <summary>
    /// Что профиль включает на каждом устройстве, по строке на устройство — для подсказки в меню трея.
    /// </summary>
    public string SummaryText => string.Join(Environment.NewLine, Devices.Count > 0
        ? Devices.Select(d => $"{d.Name}: {d.ContentText}, {d.Lighting.Brightness} %")
        : new[] { "В пресете нет устройств" });

    /// <summary>
    /// Перечитывает устройства из настроек пресета: в него записали текущую подсветку или устройства нашлись или пропали.
    /// </summary>
    public void Reload()
    {
        Devices.Clear();

        foreach (var lighting in Settings.DeviceLighting)
            Devices.Add(new ProfileDeviceViewModel(lighting, _findDevice(lighting.DeviceId)));

        OnPropertyChanged(nameof(DeviceCountText));
        OnPropertyChanged(nameof(PresetBrush));
        OnPropertyChanged(nameof(SummaryText));
    }

    public override string ToString() => Name;
}
