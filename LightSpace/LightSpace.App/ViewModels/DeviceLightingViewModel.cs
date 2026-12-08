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

    // Цвет эффекта и музыки, которые открытое устройство играет в сцене: по ним кольцо оттенка показывает цвет сцены
    private readonly EffectEditorViewModel _sceneEditor;
    private readonly MusicEditorViewModel _sceneMusic;

    // Устройства, отмеченные для группового контроля; отметки переживают пересборку списка устройств
    private readonly HashSet<string> _groupIds = new();

    /// <summary>
    /// changed вызывается после каждого изменения яркости, монитора, содержимого и его настроек.
    /// sources — откуда превью экрана и музыки берут картинку и звук.
    /// </summary>
    public DeviceLightingViewModel(AppConfig config, DeviceManager manager, FrameLoop loop, SourceHub sources, Action changed)
    {
        _config = config;
        _manager = manager;
        _loop = loop;

        // После каждой правки — новая подпись в списке устройств и новый цвет кольца оттенка
        _changed = () =>
        {
            // Групповой контроль: правка открытого устройства играет и на отмеченных
            ApplyToGroup();

            RefreshSummaries();
            OnMainColorChanged();
            changed();
        };

        // Выбор в редакторе вкладки включает её тип содержимого: само переключение вкладок ничего не меняет
        Editor = new EffectEditorViewModel(() => OnEditorChanged(ContentKindOption.Effect));
        ScreenEditor = new ScreenEditorViewModel(() => OnEditorChanged(ContentKindOption.Screen));
        MusicEditor = new MusicEditorViewModel(sources, () => OnEditorChanged(ContentKindOption.Music));
        BuiltinEditor = new BuiltinEditorViewModel(id => manager.Devices.FirstOrDefault(d => d.Id == id),
            () => OnEditorChanged(ContentKindOption.Builtin));

        // Кольцо поменяло цвет того, что устройство играет в сцене: сцена играет его сразу
        _sceneEditor = new EffectEditorViewModel(_changed);
        _sceneMusic = new MusicEditorViewModel(sources, _changed);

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
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>
    /// Вкладки эффектов устройства: «Мои», «Контроллер» — только у устройства со встроенными эффектами, «Музыка»,
    /// «Экран» — только у ленты за монитором.
    /// </summary>
    public IReadOnlyList<ContentKindOption> ContentKinds =>
        new[] { ContentKindOption.Effect, ContentKindOption.Builtin, ContentKindOption.Music, ContentKindOption.Screen }
            .Where(k => k != ContentKindOption.Builtin || BuiltinEditor.HasTiles)
            .Where(k => k != ContentKindOption.Screen || HasMonitor)
            .ToList();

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
        get => _lighting == null ? null : _viewedKind ?? PlayingContentKind;
        set
        {
            // Сегменты сбрасывают выбор в null, когда пересобираются
            if (_lighting == null || value == null || !value.IsAvailable || value == SelectedContentKind)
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
    public string PlayingText => PlayingContentKind is { } kind ? $"Сейчас играет: {kind.Title}" : "";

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
        get => SceneContent is { } scene ? scene.Kind switch
        {
            ContentKind.Effect => _sceneEditor.Parameters.OfType<ColorParameterViewModel>().FirstOrDefault()?.Color,
            ContentKind.Music => _sceneMusic.Color,
            _ => null
        } : PlayingContentKind switch
        {
            var k when k == ContentKindOption.Effect => Editor.Parameters.OfType<ColorParameterViewModel>().FirstOrDefault()?.Color,
            var k when k == ContentKindOption.Builtin && BuiltinEditor.IsColorShown => BuiltinEditor.Color,
            var k when k == ContentKindOption.Music => MusicEditor.Color,
            _ => null
        };
        set
        {
            if (value is not { } color || _lighting == null)
                return;

            // Устройство играет сцену: кольцо только показывает её цвет, менять цвет можно после «Убрать из сцены».
            // Кольцо и ползунок возвращаются к цвету сцены
            if (SceneContent != null)
            {
                OnMainColorChanged();
                return;
            }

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
    public string PlayingTitle => _lighting == null ? "" : ContentTitle(SceneContent ?? _lighting.Content, Device?.Id);

    /// <summary>
    /// Что открытое устройство играет в сцене: свой эффект в сцене или эффект сцены; null — устройство не в сцене.
    /// </summary>
    private ContentConfig? SceneContent =>
        Device is { } device && _config.Scene is { } scene && scene.Devices.FirstOrDefault(d => d.DeviceId == device.Id) is { } member
            ? scene.PlayedOwnEffect(member) ?? scene.Effect
            : null;

    /// <summary>
    /// Открытое устройство играет сцену применённого профиля вместо своей подсветки.
    /// </summary>
    public bool IsInScene => Device is { } device && _config.Scene?.Devices.Any(d => d.DeviceId == device.Id) == true;

    /// <summary>
    /// Убирает открытое устройство из сцены, которая сейчас играет: оно снова играет свою подсветку, остальные
    /// устройства сцены играют её дальше. Сцену в профиле это не меняет.
    /// </summary>
    [RelayCommand]
    private void LeaveScene()
    {
        if (Device is not { } device || _config.Scene == null)
            return;

        _config.Scene.Devices.RemoveAll(d => d.DeviceId == device.Id);

        OnPropertyChanged(nameof(IsInScene));
        EditSceneContent();
        _changed();
    }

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
    /// Мониторы, за которыми может висеть лента: «Без монитора» и все подключённые мониторы.
    /// </summary>
    public IReadOnlyList<DeviceMonitorOption> MonitorOptions { get; private set; } = Array.Empty<DeviceMonitorOption>();

    /// <summary>
    /// Открытое устройство — адресная лента: её можно повесить за монитор.
    /// </summary>
    public bool IsStripSelected => Device is { IsStrip: true };

    /// <summary>
    /// Открытая лента висит за монитором: ей доступен «Экран» — цвета краёв этого монитора.
    /// </summary>
    public bool HasMonitor => IsStripSelected && SelectedMonitor?.MonitorKey != null;

    /// <summary>
    /// Монитор, за которым висит открытая лента. Монитор, который сейчас не подключён, показывается как «Без монитора»,
    /// но в настройках не стирается.
    /// </summary>
    public DeviceMonitorOption? SelectedMonitor
    {
        get
        {
            var deviceId = Device?.Id;
            var key = _config.Monitors.FirstOrDefault(m => m.DeviceId != null && m.DeviceId == deviceId)?.MonitorKey;

            return MonitorOptions.FirstOrDefault(o => o.MonitorKey == key) ?? MonitorOptions.FirstOrDefault();
        }
        set
        {
            if (value == null || !IsStripSelected || Device is not { } device)
                return;

            // Лента висит только за одним монитором, а за монитором — только одна лента
            foreach (var monitor in _config.Monitors.Where(m => m.DeviceId == device.Id))
                monitor.DeviceId = null;

            if (value.MonitorKey != null)
            {
                var monitor = _config.Monitors.FirstOrDefault(m => m.MonitorKey == value.MonitorKey);

                if (monitor == null)
                {
                    monitor = new MonitorConfig { MonitorKey = value.MonitorKey };
                    _config.Monitors.Add(monitor);
                }

                monitor.DeviceId = device.Id;
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasMonitor));

            // Без монитора «Экрана» нет: лента, которая его играла, переходит на обычный эффект
            if (!HasMonitor && _viewedKind == ContentKindOption.Screen)
                _viewedKind = null;

            OnPropertyChanged(nameof(ContentKinds));
            OnPropertyChanged(nameof(SelectedContentKind));

            if (!HasMonitor && PlayingContentKind == ContentKindOption.Screen)
                Play(ContentKindOption.Effect);
            else
                OnContentKindChanged();

            _changed();
        }
    }

    /// <summary>
    /// Открывает страницу устройства из левого меню.
    /// </summary>
    public void OpenDevice(string deviceId)
    {
        // Мониторы могли подключить или отключить, пока страница была закрыта
        MonitorOptions = new[] { new DeviceMonitorOption(null, "Без монитора") }
            .Concat(Monitors.List().Select(m => new DeviceMonitorOption(m.Key,
                m.IsPrimary ? $"Монитор {m.Number} · основной" : $"Монитор {m.Number}")))
            .ToList();

        OnPropertyChanged(nameof(MonitorOptions));
        Show(Devices.FirstOrDefault(d => d.Id == deviceId));
    }

    /// <summary>
    /// Перечитывает устройства, их яркость и содержимое из настроек, например после применения профиля.
    /// </summary>
    public void Reload()
    {
        SyncDevices();

        // Применённый профиль мог включить или выключить сцену
        OnPropertyChanged(nameof(IsInScene));
        EditSceneContent();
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
        OnPropertyChanged(nameof(Brightness));
        OnPropertyChanged(nameof(IsInScene));
        OnPropertyChanged(nameof(IsStripSelected));
        OnPropertyChanged(nameof(SelectedMonitor));
        OnPropertyChanged(nameof(HasMonitor));

        var content = _lighting?.Content;

        Editor.Edit(content);
        ScreenEditor.Edit(content);
        MusicEditor.Edit(content);
        BuiltinEditor.Edit(content, device?.Id);

        // Вкладка «Контроллер» зависит от устройства, открытого во встроенных эффектах, — список вкладок меняется после
        // него, а раньше выбора в нём, иначе пересборка вкладок сбросила бы выбор
        OnPropertyChanged(nameof(ContentKinds));
        OnPropertyChanged(nameof(SelectedContentKind));

        OnContentKindChanged();
        EditSceneContent();
        RefreshSummaries();
    }

    /// <summary>
    /// Кольцо оттенка открывает то, что открытое устройство играет в сцене: сцену применили, убрали или устройство
    /// убрали из неё.
    /// </summary>
    private void EditSceneContent()
    {
        var content = SceneContent;

        _sceneEditor.Edit(content);
        _sceneMusic.Edit(content);

        OnMainColorChanged();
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
    }

    /// <summary>
    /// Групповой контроль: цвет, яркость и эффект открытого устройства играют на всех устройствах, отмеченных в списке.
    /// </summary>
    [ObservableProperty]
    private bool _isGroupControl;

    partial void OnIsGroupControlChanged(bool value)
    {
        // Открытое устройство — всегда в группе: им группой и управляют
        if (value && Device != null)
            Device.IsInGroup = true;

        _changed();
    }

    /// <summary>
    /// Отметку устройства в списке сняли или поставили: отмеченное сразу играет то же, что открытое.
    /// </summary>
    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LiveDeviceViewModel.IsInGroup) || sender is not LiveDeviceViewModel device)
            return;

        if (!device.IsInGroup)
        {
            _groupIds.Remove(device.Id);
            return;
        }

        _groupIds.Add(device.Id);

        if (IsGroupControl)
            _changed();
    }

    /// <summary>
    /// Переносит яркость и эффект или музыку открытого устройства на остальные устройства группы. Встроенные
    /// эффекты и экран у каждого устройства свои: их содержимое не переносится, только яркость.
    /// </summary>
    private void ApplyToGroup()
    {
        // Открыто устройство не из группы: его правки остаются на нём
        if (!IsGroupControl || _lighting == null || !_groupIds.Contains(_lighting.DeviceId))
            return;

        var source = _lighting.Content;
        var isShared = source.Kind is ContentKind.Effect or ContentKind.Music;

        foreach (var deviceId in _groupIds.Where(id => id != _lighting.DeviceId))
        {
            var lighting = _config.EnsureDeviceLighting(deviceId);
            var copy = source.Clone();

            lighting.Brightness = _lighting.Brightness;

            if (!isShared)
                continue;

            lighting.Content.Kind = copy.Kind;
            lighting.Content.EffectId = copy.EffectId;
            lighting.Content.Effects = copy.Effects;
            lighting.Content.Music = copy.Music;
        }
    }

    /// <summary>
    /// Подписи устройств в списке: сцена, которая сейчас играет, у устройств, которые в ней стоят.
    /// </summary>
    public void RefreshSummaries()
    {
        // Сцена, которая сейчас играет, — под названием её профиля
        var sceneName = _config.Scene != null ? _config.Profiles.FirstOrDefault(p => p.Id == _config.SceneProfileId)?.Name : null;

        foreach (var device in Devices)
        {
            var isInScene = sceneName != null && _config.Scene!.Devices.Any(d => d.DeviceId == device.Id);

            device.Summary = !device.IsConnected ? device.StatusTitle
                : !device.IsOn ? "Выкл"
                : isInScene ? sceneName!
                : "";
        }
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
        OnPropertyChanged(nameof(PlayingText));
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

        Devices.Clear();

        foreach (var device in _manager.Devices)
        {
            var live = new LiveDeviceViewModel(device) { IsInGroup = _groupIds.Contains(device.Id) };

            live.PropertyChanged += OnDevicePropertyChanged;
            Devices.Add(live);
        }

        // Новые строки списка — сразу с подписями: устройство могло подключиться уже в сцене
        RefreshSummaries();

        Show(Devices.FirstOrDefault(d => d.Id == openedId));
    }

    /// <summary>
    /// Один кадр живых цветов: последние цвета устройств от движка и следующий кадр превью в редакторе.
    /// </summary>
    private void OnLiveTick()
    {
        var now = _clock.Elapsed;
        var seconds = (now - _lastTick).TotalSeconds;
        _lastTick = now;

        // Превью редакторов считаются, только пока их видно
        if (_isPreviewShown)
            AdvancePreview(seconds);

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

    /// <summary>
    /// Следующий кадр превью во вкладке, которая открыта.
    /// </summary>
    private void AdvancePreview(double seconds)
    {
        if (IsMusicContent)
            MusicEditor.Advance(seconds);
        else if (IsEffectContent)
            Editor.Advance(seconds);
    }
}
