using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Devices;
using LightSpace.Engine;
using LightSpace.Engine.Effects;
using LightSpace.Engine.Frames;
using LightSpace.Engine.Sources;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Подсветка устройств: живые цвета каждого устройства для левого меню и страница устройства, открытого в меню, —
/// его яркость, монитор ленты и что на нём играет: эффект, музыка или экран со своими настройками.
/// Все правки сразу попадают в настройки и уходят движку новым снимком.
/// </summary>
public sealed partial class DeviceLightingViewModel : ObservableObject
{
    // Живые цвета и превью обновляются не чаще 30 раз в секунду
    private static readonly TimeSpan LiveInterval = TimeSpan.FromSeconds(1.0 / 30);

    private readonly AppConfig _config;
    private readonly DeviceManager _manager;
    private readonly FrameLoop _loop;
    private readonly Action _changed;
    private readonly DispatcherTimer _liveTimer;
    private readonly Stopwatch _clock = new();

    private TimeSpan _lastTick;

    // Превью редакторов видно: открыта страница устройства и окно не скрыто
    private bool _isPreviewShown;

    // Подсветка устройства, чья страница открыта; null — страница не открыта
    private DeviceLightingConfig? _lighting;

    // Открытая вкладка типа содержимого; null — та, что играет
    private ContentKindOption? _viewedKind;

    // Устройства, отмеченные в пресете, который сейчас настраивают
    private readonly HashSet<string> _presetIds = new();

    /// <summary>
    /// changed вызывается после каждого изменения яркости, монитора, содержимого и его настроек.
    /// sources — откуда превью экрана и музыки берут картинку и звук.
    /// </summary>
    public DeviceLightingViewModel(AppConfig config, DeviceManager manager, FrameLoop loop, SourceHub sources, Action changed)
    {
        _config = config;
        _manager = manager;
        _loop = loop;

        // После каждой правки — новый цвет кольца оттенка
        _changed = () =>
        {
            OnMainColorChanged();
            changed();
        };

        // Выбор в редакторе вкладки включает её тип содержимого: само переключение вкладок ничего не меняет
        Editor = new EffectEditorViewModel(() => OnEditorChanged(ContentKindOption.Effect));
        ScreenEditor = new ScreenEditorViewModel(() => OnEditorChanged(ContentKindOption.Screen));
        MusicEditor = new MusicEditorViewModel(sources, () => OnEditorChanged(ContentKindOption.Music));
        BuiltinEditor = new BuiltinEditorViewModel(id => manager.Devices.FirstOrDefault(d => d.Id == id),
            () => OnEditorChanged(ContentKindOption.Builtin));

        _manager.DevicesChanged += (_, _) => SyncDevices();
        SyncDevices();

        _liveTimer = new DispatcherTimer { Interval = LiveInterval };
        _liveTimer.Tick += (_, _) => OnLiveTick();
    }

    /// <summary>
    /// Галерея и настройки эффекта открытого устройства.
    /// </summary>
    public EffectEditorViewModel Editor { get; }

    /// <summary>
    /// Цвета экрана, если открытое устройство — лента за монитором.
    /// </summary>
    public ScreenEditorViewModel ScreenEditor { get; }

    /// <summary>
    /// Источник звука, режим и цвета музыки.
    /// </summary>
    public MusicEditorViewModel MusicEditor { get; }

    /// <summary>
    /// Встроенные эффекты открытого устройства, их скорость и цвет.
    /// </summary>
    public BuiltinEditorViewModel BuiltinEditor { get; }

    /// <summary>
    /// Найденные устройства с живыми цветами, в порядке списка устройств.
    /// </summary>
    public ObservableCollection<LiveDeviceViewModel> Devices { get; } = new();

    /// <summary>
    /// Устройство, чья страница открыта; null — страница не открыта.
    /// </summary>
    public LiveDeviceViewModel? Device { get; private set; }

    public bool HasDevice => Device != null;

    /// <summary>
    /// Почему в средней колонке нечего настраивать.
    /// </summary>
    public string EmptyTitle => Device == null ? "Устройств пока нет" : "Устройство не подключено";

    /// <summary>
    /// Яркость подсветки открытого устройства, 0–100 %.
    /// </summary>
    public double Brightness
    {
        get => _lighting?.Brightness ?? 0;
        set
        {
            var brightness = (int)Math.Round(Math.Clamp(value, 0, 100));

            if (_lighting == null || brightness == _lighting.Brightness)
                return;

            _lighting.Brightness = brightness;

            // Группа меняет только яркость: эффекты у отмеченных устройств остаются своими
            foreach (var lighting in OthersInGroup)
                lighting.Brightness = brightness;

            OnPropertyChanged();
            NotifyBrightnessLook();
            _changed();
        }
    }

    /// <summary>
    /// Насколько видно дальнее свечение вокруг кольца: тускнеет вместе с яркостью.
    /// </summary>
    public double GlowOpacity => 0.5 * Brightness / 100;

    /// <summary>
    /// Насколько видно ближнее свечение у края кольца.
    /// </summary>
    public double NearGlowOpacity => 0.55 * Brightness / 100;

    /// <summary>
    /// Насколько ярко само кольцо: при нулевой яркости оно приглушено, но цвета ещё видны.
    /// </summary>
    public double RingOpacity => 0.35 + 0.65 * Brightness / 100;

    private void NotifyBrightnessLook()
    {
        OnPropertyChanged(nameof(GlowOpacity));
        OnPropertyChanged(nameof(NearGlowOpacity));
        OnPropertyChanged(nameof(RingOpacity));
    }

    /// <summary>
    /// Вкладки эффектов устройства: «Мои», «Контроллер» — только у устройства со встроенными эффектами, «Музыка»,
    /// «Экран» — только у ленты за монитором. У группы — только то, что могут играть все: «Мои» и «Музыка».
    /// </summary>
    public IReadOnlyList<ContentKindOption> ContentKinds =>
        new[] { ContentKindOption.Effect, ContentKindOption.Builtin, ContentKindOption.Music, ContentKindOption.Screen }
            .Where(k => k != ContentKindOption.Builtin || BuiltinEditor.HasTiles)
            .Where(k => k != ContentKindOption.Screen || HasMonitor)
            .Where(k => !IsGroup || IsShared(k))
            .ToList();

    /// <summary>
    /// Содержимое переносится на всю группу. Эффекты контроллера и экран у каждого устройства свои.
    /// </summary>
    private static bool IsShared(ContentKindOption? kind) => kind == ContentKindOption.Effect || kind == ContentKindOption.Music;

    /// <summary>
    /// Тип содержимого, который сейчас играет на открытом устройстве; null — играет то, что здесь не выбрать.
    /// </summary>
    public ContentKindOption? PlayingContentKind => _lighting?.Content.Kind switch
    {
        ContentKind.Effect => ContentKindOption.Effect,
        ContentKind.Screen => ContentKindOption.Screen,
        ContentKind.Music => ContentKindOption.Music,
        ContentKind.Builtin => ContentKindOption.Builtin,
        _ => null
    };

    /// <summary>
    /// Открытая вкладка типа содержимого. Переключение вкладок только показывает их настройки: играет прежнее,
    /// пока во вкладке не выберут новый эффект или не нажмут «Включить».
    /// </summary>
    public ContentKindOption? SelectedContentKind
    {
        get
        {
            var kind = _lighting == null ? null : _viewedKind ?? PlayingContentKind;

            return IsGroup && kind != null && !IsShared(kind) ? ContentKindOption.Effect : kind;
        }
        set
        {
            // Сегменты сбрасывают выбор в null, когда пересобираются
            if (_lighting == null || value == null || value == SelectedContentKind)
                return;

            _viewedKind = value;

            OnPropertyChanged();
            OnContentKindChanged();
        }
    }

    /// <summary>
    /// Открытая вкладка — не та, что играет: видна кнопка «Включить».
    /// </summary>
    public bool IsViewedKindIdle => SelectedContentKind != null && SelectedContentKind != PlayingContentKind;

    /// <summary>
    /// Играет встроенный эффект устройства — в боковой панели его настройки, а не настройки эффекта из галереи.
    /// </summary>
    public bool IsBuiltinPlaying => PlayingContentKind == ContentKindOption.Builtin;

    /// <summary>
    /// Что сейчас играет, для подписи над вкладкой, которая не играет.
    /// </summary>
    public string PlayingText => $"Сейчас играет: {PlayingTitle}";

    public bool IsEffectContent => SelectedContentKind == ContentKindOption.Effect;

    public bool IsScreenContent => SelectedContentKind == ContentKindOption.Screen;

    public bool IsMusicContent => SelectedContentKind == ContentKindOption.Music;

    public bool IsBuiltinContent => SelectedContentKind == ContentKindOption.Builtin;

    /// <summary>
    /// Главный цвет того, что играет на открытом устройстве: первый цвет эффекта, цвет встроенного эффекта или
    /// музыки. null — у того, что играет, своего цвета нет.
    /// </summary>
    public RgbColor? MainColor
    {
        get => PlayingContentKind switch
        {
            // Цвет эффекта контроллера у каждого устройства группы свой
            var k when IsGroup && !IsShared(k) => null,
            var k when k == ContentKindOption.Effect => Editor.Parameters.OfType<ColorParameterViewModel>().FirstOrDefault()?.Color,
            var k when k == ContentKindOption.Builtin && BuiltinEditor.IsColorShown => BuiltinEditor.Color,
            var k when k == ContentKindOption.Music => MusicEditor.Color,
            _ => null
        };
        set
        {
            if (value is not { } color || _lighting == null)
                return;

            if (PlayingContentKind == ContentKindOption.Effect)
            {
                if (Editor.Parameters.OfType<ColorParameterViewModel>().FirstOrDefault() is { } parameter)
                    parameter.Color = color;
            }
            else if (PlayingContentKind == ContentKindOption.Builtin && BuiltinEditor.IsColorShown)
            {
                BuiltinEditor.UseColor = true;
                BuiltinEditor.Color = color;
            }
            else if (PlayingContentKind == ContentKindOption.Music)
            {
                MusicEditor.IsSingleColor = true;
                MusicEditor.Color = color;
            }
        }
    }

    /// <summary>
    /// У того, что играет на открытом устройстве, есть главный цвет: его можно менять кольцом оттенка.
    /// </summary>
    public bool HasMainColor => MainColor != null;

    /// <summary>
    /// Главный цвет кистью для свечения за кольцом; прозрачная, если цвета нет.
    /// </summary>
    public Brush MainBrush
    {
        get
        {
            if (MainColor is not { } color)
                return Brushes.Transparent;

            var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
            brush.Freeze();

            return brush;
        }
    }

    /// <summary>
    /// Дорожка ползунка яркости: от погашенного к главному цвету; без своего цвета — к светлому серому.
    /// </summary>
    public Brush BrightnessTrack
    {
        get
        {
            var color = MainColor ?? new RgbColor(0xA1, 0xA1, 0xA6);
            var brush = new LinearGradientBrush(Color.FromRgb(0x2C, 0x2C, 0x2F), Color.FromRgb(color.R, color.G, color.B), 0);
            brush.Freeze();

            return brush;
        }
    }

    /// <summary>
    /// Оттенок главного цвета, 0–360°. Насыщенность и яркость цвета сохраняются; у белого и чёрного — полные.
    /// </summary>
    public double Hue
    {
        get => MainColor?.ToHsv().Hue ?? 0;
        set
        {
            if (MainColor is not { } color)
                return;

            var (hue, saturation, brightness) = color.ToHsv();

            if (Math.Abs(hue - value) < 0.5)
                return;

            // У почти белого или почти чёрного цвета оттенка не видно — он становится полным цветом
            if (saturation < 0.05 || brightness < 0.05)
            {
                saturation = 1;
                brightness = 1;
            }

            MainColor = RgbColor.FromHsv(value, saturation, brightness);
        }
    }

    /// <summary>
    /// Готовые цвета под кольцом оттенка: мягкие, по кругу оттенков.
    /// </summary>
    public IReadOnlyList<ColorPreset> ColorPresets { get; } = new ColorPreset[]
    {
        new("Розовый", new RgbColor(255, 110, 170)),
        new("Коралловый", new RgbColor(255, 110, 100)),
        new("Оранжевый", new RgbColor(255, 130, 40)),
        new("Оливковый", new RgbColor(155, 180, 0)),
        new("Изумрудный", new RgbColor(0, 200, 140)),
        new("Бирюзовый", new RgbColor(0, 195, 210)),
        new("Голубой", new RgbColor(0, 175, 255)),
        new("Васильковый", new RgbColor(125, 155, 255)),
        new("Сиреневый", new RgbColor(180, 135, 255)),
        new("Орхидея", new RgbColor(230, 120, 225))
    };

    /// <summary>
    /// Название того, что играет на открытом устройстве, под яркостью в середине кольца.
    /// </summary>
    public string PlayingTitle => _lighting == null ? "" : ContentTitle(_lighting.Content, Device?.Id);

    /// <summary>
    /// Ставит готовый цвет главным цветом того, что играет.
    /// </summary>
    [RelayCommand]
    private void SetMainColor(ColorPreset? preset)
    {
        if (preset != null)
            MainColor = preset.Color;
    }

    /// <summary>
    /// Открытая лента висит за подключённым монитором: ей доступен «Экран» — цвета краёв этого монитора, а ленте одного
    /// цвета — его средний цвет.
    /// </summary>
    private bool HasMonitor => Device is { IsKeyboard: false } device
        && _config.Monitors.FirstOrDefault(m => m.DeviceId == device.Id) is { } bound
        && Monitors.List().Any(m => m.Key == bound.MonitorKey);

    /// <summary>
    /// Открывает страницу устройства из левого меню.
    /// </summary>
    public void OpenDevice(string deviceId)
    {
        Show(Devices.FirstOrDefault(d => d.Id == deviceId));
    }

    /// <summary>
    /// Ленту повесили за монитор или сняли с него: у открытой ленты появляется или пропадает вкладка «Экран».
    /// </summary>
    public void RefreshMonitor()
    {
        if (!HasMonitor && _viewedKind == ContentKindOption.Screen)
            _viewedKind = null;

        OnPropertyChanged(nameof(ContentKinds));
        OnPropertyChanged(nameof(SelectedContentKind));

        OnContentKindChanged();
        OnMainColorChanged();
    }

    /// <summary>
    /// Перечитывает устройства, их яркость и содержимое из настроек, например после применения профиля.
    /// </summary>
    public void Reload()
    {
        SyncDevices();
    }

    /// <summary>
    /// Включает живые цвета устройств, пока окно видно (они нужны и значкам в левом меню), и превью редакторов,
    /// пока открыта страница устройства; выключает, когда окно скрыто или открыта другая страница.
    /// </summary>
    public void SetLive(bool isLive, bool isPageShown)
    {
        var isPreviewShown = isLive && isPageShown;

        // Пока превью не видно, монитор и звук для него не снимаются
        if (isPreviewShown != _isPreviewShown)
        {
            _isPreviewShown = isPreviewShown;

            if (!isPreviewShown)
                StopPreviews();
        }

        if (isLive == _liveTimer.IsEnabled)
            return;

        _loop.IsLiveColorsWanted = isLive;

        if (!isLive)
        {
            _liveTimer.Stop();
            _clock.Stop();
            return;
        }

        _clock.Restart();
        _lastTick = TimeSpan.Zero;
        _liveTimer.Start();
    }

    /// <summary>
    /// «Включить» на вкладке, которая не играет: на устройстве начинает играть её тип содержимого с её настройками.
    /// </summary>
    [RelayCommand]
    private void PlayViewedKind()
    {
        if (SelectedContentKind is { } kind)
            Play(kind);
    }

    /// <summary>
    /// В редакторе вкладки что-то выбрали или поменяли: на устройстве начинает играть тип этой вкладки.
    /// </summary>
    private void OnEditorChanged(ContentKindOption kind)
    {
        if (_lighting != null && PlayingContentKind != kind)
        {
            Play(kind);
            return;
        }

        ShareContent();
        _changed();
    }

    /// <summary>
    /// Включает на открытом устройстве тип содержимого kind.
    /// </summary>
    private void Play(ContentKindOption kind)
    {
        var content = _lighting?.Content;

        var contentKind = kind == ContentKindOption.Screen ? ContentKind.Screen
            : kind == ContentKindOption.Music ? ContentKind.Music
            : kind == ContentKindOption.Builtin ? ContentKind.Builtin
            : ContentKind.Effect;

        if (content == null || contentKind == content.Kind)
            return;

        content.Kind = contentKind;

        ShareContent();
        OnContentKindChanged();
        _changed();
    }

    /// <summary>
    /// Показывает страницу устройства: редакторы открывают его содержимое, открывается вкладка того, что играет.
    /// null — страница закрыта.
    /// </summary>
    private void Show(LiveDeviceViewModel? device)
    {
        Device = device;
        _lighting = device != null ? _config.EnsureDeviceLighting(device.Id) : null;
        _viewedKind = null;

        OnPropertyChanged(nameof(Device));
        OnPropertyChanged(nameof(HasDevice));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(Brightness));
        NotifyBrightnessLook();

        var content = _lighting?.Content;

        Editor.Edit(content);
        ScreenEditor.Edit(content);
        MusicEditor.Edit(content);
        BuiltinEditor.Edit(content, device?.Id);

        // Вкладка «Контроллер» зависит от устройства, открытого во встроенных эффектах, — список вкладок меняется после
        // него, а раньше выбора в нём, иначе пересборка вкладок сбросила бы выбор
        OnGroupChanged();
    }

    /// <summary>
    /// Главный цвет мог смениться: кольцо оттенка, свечение за ним и подпись в середине показывают его заново.
    /// </summary>
    private void OnMainColorChanged()
    {
        OnPropertyChanged(nameof(MainColor));
        OnPropertyChanged(nameof(HasMainColor));
        OnPropertyChanged(nameof(MainBrush));
        OnPropertyChanged(nameof(Hue));
        OnPropertyChanged(nameof(PlayingTitle));
        OnPropertyChanged(nameof(PlayingText));
        OnPropertyChanged(nameof(BrightnessTrack));
    }

    /// <summary>
    /// Групповой контроль: в списке отмечают несколько устройств, и правки открытого играют сразу на всех отмеченных.
    /// Сама отметка ничего на устройстве не меняет.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AreMarksShown), nameof(IsGroupMarkShown))]
    private bool _isGroupControl;

    /// <summary>
    /// У устройств в списке видны отметки: включён групповой контроль или настраивают пресет.
    /// </summary>
    public bool AreMarksShown => IsGroupControl || IsEditingPreset;

    /// <summary>
    /// Видна отметка группы. Пока настраивают пресет, у устройства одна отметка — пресета, и группа играет на ней.
    /// </summary>
    public bool IsGroupMarkShown => IsGroupControl && !IsEditingPreset;

    /// <summary>
    /// Правки сейчас играют на нескольких устройствах: открытое отмечено, и кроме него — ещё хотя бы одно.
    /// </summary>
    public bool IsGroup => IsGroupControl && Device != null && IsMarked(Device) && Devices.Count(IsMarked) > 1;

    /// <summary>
    /// Группе можно дать одинаковую подсветку: эффект или музыку открытого устройства умеют играть все.
    /// </summary>
    public bool CanMatchGroup => IsGroup && IsShared(PlayingContentKind);

    /// <summary>
    /// Заголовок средней колонки: название открытого устройства, а у группы — сколько в ней устройств.
    /// </summary>
    public string Title => IsGroup ? DeviceWords.Count(Devices.Count(IsMarked)) : Device?.Name ?? "";

    /// <summary>
    /// Устройства, на которых играют правки: открытое или вся группа.
    /// </summary>
    public IReadOnlyList<string> EditedDeviceIds => IsGroup ? Devices.Where(IsMarked).Select(d => d.Id).ToList()
        : Device != null ? [Device.Id]
        : [];

    /// <summary>
    /// Отмечены все устройства списка. Поставить или снять — отметить или снять все сразу; открытое остаётся в группе.
    /// </summary>
    public bool AreAllMarked
    {
        get => Markable.Any() && Markable.All(IsMarked);
        set
        {
            foreach (var device in Markable)
            {
                if (IsEditingPreset)
                    device.IsInPreset = value;
                else
                    device.IsInGroup = value || device == Device;
            }
        }
    }

    /// <summary>
    /// Устройства, у которых есть отметка: в пресет входят любые, в группу — только подключённые.
    /// </summary>
    private IEnumerable<LiveDeviceViewModel> Markable => Devices.Where(d => IsEditingPreset || d.IsConnected);

    private bool IsMarked(LiveDeviceViewModel device) => IsEditingPreset ? device.IsInPreset : device.IsInGroup;

    /// <summary>
    /// Подсветка остальных устройств группы; без группы — пусто.
    /// </summary>
    private IEnumerable<DeviceLightingConfig> OthersInGroup => IsGroup
        ? Devices.Where(d => d != Device && IsMarked(d)).Select(d => _config.EnsureDeviceLighting(d.Id))
        : [];

    partial void OnIsGroupControlChanged(bool value)
    {
        // Группу каждый раз собирают заново, начиная с открытого устройства: им группой и управляют
        foreach (var device in Devices)
            device.IsInGroup = value && !IsEditingPreset && device == Device;

        OnGroupChanged();
    }

    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not LiveDeviceViewModel device)
            return;

        if (e.PropertyName == nameof(LiveDeviceViewModel.IsInPreset))
        {
            if (device.IsInPreset)
                _presetIds.Add(device.Id);
            else
                _presetIds.Remove(device.Id);
        }
        else if (e.PropertyName != nameof(LiveDeviceViewModel.IsInGroup))
        {
            return;
        }

        OnGroupChanged();
    }

    /// <summary>
    /// Открыли другое устройство или сменился состав группы: заголовок, вкладки эффектов, кольцо оттенка и отметка «Все»
    /// показывают их заново.
    /// </summary>
    private void OnGroupChanged()
    {
        OnPropertyChanged(nameof(AreAllMarked));
        OnPropertyChanged(nameof(IsGroup));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(ContentKinds));
        OnPropertyChanged(nameof(SelectedContentKind));

        OnContentKindChanged();
        OnMainColorChanged();
    }

    /// <summary>
    /// Повторяет яркость и эффект или музыку открытого устройства на всей группе.
    /// </summary>
    [RelayCommand]
    private void MatchGroup()
    {
        if (_lighting == null)
            return;

        foreach (var lighting in OthersInGroup)
            lighting.Brightness = _lighting.Brightness;

        ShareContent();
        _changed();
    }

    /// <summary>
    /// Переносит на остальные устройства группы то, что играет на открытом: эффект с его настройками или музыку.
    /// Настройки остальных эффектов у каждого устройства остаются своими.
    /// </summary>
    private void ShareContent()
    {
        if (_lighting == null || !IsShared(PlayingContentKind))
            return;

        foreach (var lighting in OthersInGroup)
        {
            var copy = _lighting.Content.Clone();
            var content = lighting.Content;

            content.Kind = copy.Kind;

            if (copy.Kind == ContentKind.Music)
            {
                content.Music = copy.Music;
                continue;
            }

            content.EffectId = copy.EffectId;

            if (copy.Effects.TryGetValue(copy.EffectId, out var values))
                content.Effects[copy.EffectId] = values;
            else
                content.Effects.Remove(copy.EffectId);
        }
    }

    /// <summary>
    /// Пресет настраивают: у устройств в списке видны отметки, какие из них войдут в пресет.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AreMarksShown), nameof(IsGroupMarkShown), nameof(AreAllMarked))]
    private bool _isEditingPreset;

    /// <summary>
    /// Устройства, отмеченные в настраиваемом пресете.
    /// </summary>
    public IReadOnlyCollection<string> PresetDeviceIds => _presetIds;

    /// <summary>
    /// Начинает настройку пресета: отмечены устройства deviceIds — те, что были в пресете в последний раз.
    /// </summary>
    public void StartPresetEdit(IEnumerable<string> deviceIds)
    {
        IsGroupControl = false;

        _presetIds.Clear();
        _presetIds.UnionWith(deviceIds);

        foreach (var device in Devices)
            device.IsInPreset = _presetIds.Contains(device.Id);

        IsEditingPreset = true;
    }

    /// <summary>
    /// Заканчивает настройку пресета: отметки пропадают.
    /// </summary>
    public void StopPresetEdit()
    {
        IsGroupControl = false;
        IsEditingPreset = false;
        _presetIds.Clear();

        foreach (var device in Devices)
            device.IsInPreset = false;
    }

    /// <summary>
    /// Название содержимого content, которое играет на устройстве deviceId.
    /// </summary>
    private string ContentTitle(ContentConfig content, string? deviceId)
    {
        switch (content.Kind)
        {
            case ContentKind.Music:
                return ContentKindOption.Music.Title;
            case ContentKind.Screen:
                return ContentKindOption.Screen.Title;
            case ContentKind.Builtin:
            {
                var effects = (_manager.Devices.FirstOrDefault(d => d.Id == deviceId)?.Device as IBuiltinEffectsDevice)?.BuiltinEffects;
                var effect = deviceId != null && content.Builtin.Effects.TryGetValue(deviceId, out var id)
                    ? effects?.FirstOrDefault(e => e.Id == id)
                    : null;

                return effect?.Title ?? ContentKindOption.Builtin.Title;
            }
            default:
                return (EffectLibrary.All.FirstOrDefault(e => e.Id == content.EffectId) ?? EffectLibrary.Solid).Title;
        }
    }

    /// <summary>
    /// Сменился тип содержимого или открытое устройство: показываются редактор и превью этого типа, превью музыки,
    /// которого больше не видно, отпускает свой источник.
    /// </summary>
    private void OnContentKindChanged()
    {
        OnPropertyChanged(nameof(IsEffectContent));
        OnPropertyChanged(nameof(IsScreenContent));
        OnPropertyChanged(nameof(IsMusicContent));
        OnPropertyChanged(nameof(IsBuiltinContent));
        OnPropertyChanged(nameof(PlayingContentKind));
        OnPropertyChanged(nameof(IsViewedKindIdle));
        OnPropertyChanged(nameof(CanMatchGroup));
        OnPropertyChanged(nameof(IsBuiltinPlaying));

        // Выделена плитка только того, что играет
        Editor.IsPlaying = PlayingContentKind == ContentKindOption.Effect;
        BuiltinEditor.IsPlaying = IsBuiltinPlaying;

        if (!IsMusicContent)
            MusicEditor.StopPreview();
    }

    private void StopPreviews()
    {
        MusicEditor.StopPreview();
    }

    /// <summary>
    /// Приводит устройства к списку менеджера: после поиска у них могли смениться возможности и состояние.
    /// Открытая страница остаётся открытой, если устройство ещё есть, и показывает его настройки заново.
    /// </summary>
    private void SyncDevices()
    {
        var openedId = Device?.Id;
        var groupIds = Devices.Where(d => d.IsInGroup).Select(d => d.Id).ToHashSet();

        Devices.Clear();

        foreach (var device in _manager.Devices)
        {
            var live = new LiveDeviceViewModel(device)
            {
                // Устройство без связи выходит из группы: правки до него не дойдут
                IsInGroup = device.Device != null && groupIds.Contains(device.Id),
                IsInPreset = _presetIds.Contains(device.Id)
            };

            live.PropertyChanged += OnDevicePropertyChanged;
            Devices.Add(live);
        }

        Show(Devices.FirstOrDefault(d => d.Id == openedId));

        // Управлять больше нечем: все отмеченные устройства пропали
        if (IsGroupMarkShown && !Devices.Any(d => d.IsInGroup))
            IsGroupControl = false;
    }

    /// <summary>
    /// Один кадр живых цветов: последние цвета устройств от движка и следующий кадр превью в редакторе.
    /// </summary>
    private void OnLiveTick()
    {
        var now = _clock.Elapsed;
        var seconds = (now - _lastTick).TotalSeconds;
        _lastTick = now;

        // Превью музыки считается, только пока его видно
        if (_isPreviewShown && IsMusicContent)
            MusicEditor.Advance(seconds);

        var live = _loop.LiveColors;

        foreach (var device in Devices)
        {
            // Выключенному устройству кадры считаются, но до него не доходят — цветов у него нет
            var colors = device.IsOn && live is { IsLightingEnabled: true } && live.Devices.TryGetValue(device.Id, out var found) ? found : null;

            device.Show(colors?.Colors, colors?.Brightness ?? 100);
            device.IsBuiltinPlaying = colors?.IsBuiltin == true;
            device.RefreshStatus();
        }
    }
}
