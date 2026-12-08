using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Effects;
using LightSpace.Engine.Scene;
using LightSpace.Engine.Sources;
using LightSpace.Engine.Space;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Сцена профиля: какие устройства в неё входят, где они стоят на холсте, какой эффект играют, куда он идёт
/// и с какой яркостью. Все правки сразу попадают в настройки профиля; на устройствах сцена включится, когда профиль применят.
/// </summary>
public sealed partial class ProfileSceneViewModel : ObservableObject
{
    // Эффект новой сцены: на нём сразу видно, как цвет переходит с устройства на устройство
    private const string NewSceneEffectId = "rainbow";

    // Момент эффекта, с которого начинается превью: не самое начало, чтобы картинка сразу была «живой»
    private const double PreviewStartTime = 3.3;

    // Встроенный эффект играет сам контроллер — на холсте устройство с ним серое
    private static readonly RgbColor BuiltinPreviewColor = new(0x60, 0x64, 0x70);

    private readonly ProfileConfig _profile;
    private readonly Func<string, ManagedDevice?> _findDevice;
    private readonly Func<string, MonitorConfig?> _findMonitor;
    private readonly Action _changed;
    private readonly SourceHub _sources;

    private double _time = PreviewStartTime;

    // Музыка сцены на холсте: свой отклик на звук, как у потока кадров
    private MusicPlayback _music = new();

    /// <summary>
    /// findDevice находит известное устройство по идентификатору; changed вызывается после каждой правки сцены.
    /// findMonitor находит монитор, за которым висит лента; без него вид «Монитор» берёт раскладку по умолчанию.
    /// sources — откуда превью музыки берёт звук.
    /// </summary>
    public ProfileSceneViewModel(ProfileConfig profile, Func<string, ManagedDevice?> findDevice, Action changed,
        Func<string, MonitorConfig?>? findMonitor = null, SourceHub? sources = null)
    {
        _profile = profile;
        _findDevice = findDevice;
        _findMonitor = findMonitor ?? (_ => null);
        _changed = changed;
        _sources = sources ?? new SourceHub();

        Editor = new EffectEditorViewModel(OnEditorChanged);
        Music = new MusicEditorViewModel(_sources, OnMusicChanged);

        Reload();
    }

    /// <summary>
    /// Галерея эффектов сцены.
    /// </summary>
    public EffectEditorViewModel Editor { get; }

    /// <summary>
    /// Музыка сцены: источник звука, режим, цвета и отклик.
    /// </summary>
    public MusicEditorViewModel Music { get; }

    /// <summary>
    /// Сцена играет музыку, а не эффект из галереи.
    /// </summary>
    public bool IsMusic => _profile.Scene?.Effect.Kind == ContentKind.Music;

    /// <summary>
    /// Вкладка эффекта сцены: 0 — «Эффекты», 1 — «Музыка». Смена вкладки сразу меняет то, что играет сцена.
    /// </summary>
    public int ContentTab
    {
        get => IsMusic ? 1 : 0;
        set
        {
            var kind = value == 1 ? ContentKind.Music : ContentKind.Effect;

            if (_profile.Scene is not { } scene || scene.Effect.Kind == kind)
                return;

            scene.Effect.Kind = kind;
            _music = new MusicPlayback();

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMusic));
            OnPropertyChanged(nameof(SummaryText));
            OnSceneChanged();
        }
    }

    /// <summary>
    /// Холст больше не виден: звук для превью музыки больше не нужен.
    /// </summary>
    public void StopPreview()
    {
        Music.StopPreview();
    }

    /// <summary>
    /// Куда идёт эффект сцены.
    /// </summary>
    public IReadOnlyList<SceneChoice<SceneDirection>> Directions { get; } = new[]
    {
        new SceneChoice<SceneDirection>(SceneDirection.LeftToRight, "Слева направо"),
        new SceneChoice<SceneDirection>(SceneDirection.RightToLeft, "Справа налево"),
        new SceneChoice<SceneDirection>(SceneDirection.TopToBottom, "Сверху вниз"),
        new SceneChoice<SceneDirection>(SceneDirection.BottomToTop, "Снизу вверх"),
        new SceneChoice<SceneDirection>(SceneDirection.FromCenter, "Из центра")
    };

    /// <summary>
    /// У профиля есть сцена.
    /// </summary>
    public bool HasScene => _profile.Scene != null;

    /// <summary>
    /// Устройства профиля: какие из них входят в сцену.
    /// </summary>
    public ObservableCollection<SceneMemberViewModel> Members { get; } = new();

    /// <summary>
    /// Устройства сцены на холсте.
    /// </summary>
    public ObservableCollection<SceneDeviceViewModel> Devices { get; } = new();

    public bool HasDevices => Devices.Count > 0;

    /// <summary>
    /// Устройство, выбранное на холсте: его можно повернуть и поменять ему размер; null — ничего не выбрано.
    /// </summary>
    [ObservableProperty]
    private SceneDeviceViewModel? _selectedDevice;

    public bool HasSelectedDevice => SelectedDevice != null;

    partial void OnSelectedDeviceChanged(SceneDeviceViewModel? oldValue, SceneDeviceViewModel? newValue)
    {
        if (oldValue != null)
            oldValue.IsSelected = false;

        if (newValue != null)
            newValue.IsSelected = true;

        OnPropertyChanged(nameof(HasSelectedDevice));
    }

    /// <summary>
    /// Кадр превью пересчитан: холст рисует устройства заново.
    /// </summary>
    public event Action? Rendered;

    /// <summary>
    /// Каждое устройство играет эффект целиком, все в такт; false — эффект идёт по холсту с устройства на устройство.
    /// </summary>
    public bool IsSynced
    {
        get => _profile.Scene?.Spread == SceneSpread.Synced;
        set
        {
            var spread = value ? SceneSpread.Synced : SceneSpread.Space;

            if (_profile.Scene is not { } scene || scene.Spread == spread)
                return;

            scene.Spread = spread;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsSpaceSpread));
            OnPropertyChanged(nameof(SelectedSpread));
            OnSceneChanged();
        }
    }

    /// <summary>
    /// Эффект идёт по холсту: места устройств на холсте важны.
    /// </summary>
    public bool IsSpaceSpread => _profile.Scene?.Spread == SceneSpread.Space;

    /// <summary>
    /// Как эффект сцены ложится на устройства: растягивается на всю сцену или играет на каждом отдельно.
    /// </summary>
    public IReadOnlyList<SceneChoice<SceneSpread>> Spreads { get; } = new[]
    {
        new SceneChoice<SceneSpread>(SceneSpread.Space, "Растянуть на всю сцену"),
        new SceneChoice<SceneSpread>(SceneSpread.Synced, "Каждому отдельно")
    };

    /// <summary>
    /// Как эффект сцены ложится на устройства; null — сцены нет.
    /// </summary>
    public SceneChoice<SceneSpread>? SelectedSpread
    {
        get => _profile.Scene is { } scene ? Spreads.First(s => s.Value == scene.Spread) : null;
        set
        {
            // Сегменты сбрасывают выбор в null, когда пересобираются
            if (value == null)
                return;

            IsSynced = value.Value == SceneSpread.Synced;
        }
    }

    /// <summary>
    /// Эффект сцены играет на всех устройствах сцены; false — устройства со своим эффектом играют его.
    /// Свои эффекты не забываются: выключили переключатель — у устройств те же эффекты, что были.
    /// </summary>
    public bool IsWholeScene
    {
        get => _profile.Scene?.IsWholeScene == true;
        set
        {
            if (_profile.Scene is not { } scene || scene.IsWholeScene == value)
                return;

            scene.IsWholeScene = value;
            OnPropertyChanged();
            OnSceneChanged();
        }
    }

    /// <summary>
    /// Куда идёт эффект; null — сцены нет.
    /// </summary>
    public SceneChoice<SceneDirection>? SelectedDirection
    {
        get => _profile.Scene is { } scene ? Directions.First(d => d.Value == scene.Direction) : null;
        set
        {
            if (value == null || _profile.Scene is not { } scene || scene.Direction == value.Value)
                return;

            scene.Direction = value.Value;
            OnPropertyChanged();
            OnSceneChanged();
        }
    }

    /// <summary>
    /// Яркость всех устройств сцены, 0–100 %.
    /// </summary>
    public double Brightness
    {
        get => _profile.Scene?.Brightness ?? 100;
        set
        {
            if (_profile.Scene is not { } scene)
                return;

            var brightness = (int)Math.Round(Math.Clamp(value, 0, 100));

            if (brightness == scene.Brightness)
                return;

            scene.Brightness = brightness;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>
    /// Короткое описание сцены для подсказки в меню трея; null — сцены нет.
    /// </summary>
    public string? SummaryText => _profile.Scene is { } scene
        ? $"Сцена: {(scene.Effect.Kind == ContentKind.Music ? "Музыка" : EffectLibrary.FindOrSolid(scene.Effect.EffectId).Title)}, "
          + $"устройств {scene.Devices.Count}, {scene.Brightness} %"
        : null;

    /// <summary>
    /// Собирает сцену из подключённых и известных устройств профиля: они встают на холсте в ряд слева направо.
    /// </summary>
    [RelayCommand]
    private void Build()
    {
        if (_profile.Scene != null)
            return;

        var scene = new SceneConfig { Effect = new ContentConfig { Kind = ContentKind.Effect, EffectId = NewSceneEffectId } };
        var deviceIds = _profile.DeviceLighting.Select(l => l.DeviceId).Where(id => _findDevice(id) != null).ToList();

        for (var i = 0; i < deviceIds.Count; i++)
        {
            scene.Devices.Add(new SceneDeviceConfig
            {
                DeviceId = deviceIds[i],
                X = (i + 0.5) / deviceIds.Count,
                Y = 0.5,
                Size = Math.Clamp(0.9 / deviceIds.Count, SceneDeviceConfig.MinSize, SceneDeviceConfig.MaxSize)
            });
        }

        _profile.Scene = scene;

        Reload();
        _changed();
    }

    /// <summary>
    /// Убирает сцену из профиля: её устройства снова играют то, что профиль включает на каждом из них.
    /// </summary>
    [RelayCommand]
    private void Remove()
    {
        if (_profile.Scene == null)
            return;

        _profile.Scene = null;

        Reload();
        _changed();
    }

    /// <summary>
    /// На холсте щёлкнули по устройству или мимо них: передаётся идентификатор устройства, null — мимо.
    /// </summary>
    public event Action<string?>? DevicePicked;

    /// <summary>
    /// Выбирает устройство щелчком по холсту; null — щёлкнули мимо устройств.
    /// </summary>
    public void Pick(SceneDeviceViewModel? device)
    {
        SelectedDevice = device;
        DevicePicked?.Invoke(device?.DeviceId);
    }

    /// <summary>
    /// Поворачивает выбранное устройство на четверть оборота.
    /// </summary>
    [RelayCommand]
    private void RotateSelected()
    {
        if (SelectedDevice == null)
            return;

        SelectedDevice.Rotate();
        OnPlacementChanged();
    }

    /// <summary>
    /// Убирает выбранное устройство из сцены — и подключённое, и забытое: оно снова играет то, что профиль включает на нём.
    /// </summary>
    [RelayCommand]
    private void RemoveSelected()
    {
        if (SelectedDevice is not { } device || _profile.Scene is not { } scene)
            return;

        scene.Devices.RemoveAll(d => d.DeviceId == device.DeviceId);

        SelectedDevice = null;
        Devices.Remove(device);
        ReloadMembers();

        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(SummaryText));
        OnSceneChanged();
    }

    /// <summary>
    /// Место, размер или поворот устройства на холсте поменяли: превью и сохранённая сцена показывают новое.
    /// </summary>
    public void OnPlacementChanged()
    {
        Render();
        _changed();
    }

    /// <summary>
    /// Устройство убрали из профиля: из сцены оно тоже уходит.
    /// </summary>
    public void RemoveDevice(string deviceId)
    {
        if (_profile.Scene?.Devices.RemoveAll(d => d.DeviceId == deviceId) > 0)
            Reload();
        else
            ReloadMembers();
    }

    /// <summary>
    /// Устройство добавили в профиль: если сцена собрана, оно встаёт и в неё, в середину холста.
    /// </summary>
    public void IncludeDevice(string deviceId)
    {
        ReloadMembers();

        if (Members.FirstOrDefault(m => m.DeviceId == deviceId) is { IsIncluded: false } member)
            member.IsIncluded = true;
    }

    /// <summary>
    /// Продвигает превью на seconds секунд с учётом скорости эффекта и пересчитывает цвета устройств.
    /// </summary>
    public void Advance(double seconds)
    {
        if (_profile.Scene is not { } scene)
            return;

        // Музыка на холсте следует за звуком тем же откликом, что и на устройствах; превью в редакторе — тоже
        if (scene.Effect.Kind == ContentKind.Music)
        {
            var settings = MusicSettings.From(scene.Effect.Music);

            Music.Advance(seconds);
            _music.Advance(settings, _sources.LevelsOf(settings.Input), seconds);
        }
        else
        {
            Music.StopPreview();
        }

        var effect = EffectLibrary.FindOrSolid(scene.Effect.EffectId);

        _time += seconds * effect.Number(ValuesOf(scene.Effect, effect), "speed");
        Render();
    }

    /// <summary>
    /// Перечитывает сцену из настроек профиля, например после записи в профиль текущей подсветки.
    /// </summary>
    public void Reload()
    {
        var scene = _profile.Scene;

        SelectedDevice = null;
        Devices.Clear();

        foreach (var placement in scene?.Devices ?? new List<SceneDeviceConfig>())
            Devices.Add(NewDevice(placement));

        ReloadMembers();

        Editor.Edit(scene?.Effect);
        Editor.IsPlaying = scene != null;
        Music.Edit(scene?.Effect);
        _music = new MusicPlayback();

        OnPropertyChanged(nameof(HasScene));
        OnPropertyChanged(nameof(IsMusic));
        OnPropertyChanged(nameof(ContentTab));
        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(IsWholeScene));
        OnPropertyChanged(nameof(IsSynced));
        OnPropertyChanged(nameof(IsSpaceSpread));
        OnPropertyChanged(nameof(SelectedSpread));
        OnPropertyChanged(nameof(SelectedDirection));
        OnPropertyChanged(nameof(Brightness));
        OnPropertyChanged(nameof(SummaryText));

        Render();
    }

    /// <summary>
    /// Сцену открыли как группу: эффект группы играет целиком на каждом её устройстве, с общими временем и настройками;
    /// свои эффекты устройств и расстановка на холсте не играют.
    /// </summary>
    public void UseAsGroup()
    {
        if (_profile.Scene is not { } scene || (scene.Spread == SceneSpread.Synced && scene.IsWholeScene))
            return;

        scene.Spread = SceneSpread.Synced;
        scene.IsWholeScene = true;

        Reload();
        _changed();
    }

    /// <summary>
    /// Состав сцены: известные устройства профиля и устройства, которые уже стоят в сцене.
    /// </summary>
    private void ReloadMembers()
    {
        Members.Clear();

        if (_profile.Scene is not { } scene)
            return;

        var deviceIds = _profile.DeviceLighting.Select(l => l.DeviceId)
            .Concat(scene.Devices.Select(d => d.DeviceId))
            .Distinct();

        foreach (var deviceId in deviceIds)
        {
            if (_findDevice(deviceId) is not { } device)
                continue;

            var isIncluded = scene.Devices.Any(d => d.DeviceId == deviceId);

            Members.Add(new SceneMemberViewModel(deviceId, device.Name, isIncluded, OnMemberToggled));
        }
    }

    private SceneDeviceViewModel NewDevice(SceneDeviceConfig placement)
    {
        var device = _findDevice(placement.DeviceId);
        var icon = device?.Settings.Icon ?? (device?.Capabilities?.IsKeyboard == true ? DeviceIcons.Keyboard : DeviceIcons.Strip);

        return new SceneDeviceViewModel(placement, device?.Name ?? "Забытое устройство", icon,
            device?.Geometry ?? DeviceGeometry.Single(placement.DeviceId), _findMonitor(placement.DeviceId), _findDevice, OnPlacementChanged);
    }

    /// <summary>
    /// Устройство включили в сцену или убрали из неё. Новое устройство встаёт в середину холста.
    /// </summary>
    private void OnMemberToggled(SceneMemberViewModel member, bool isIncluded)
    {
        if (_profile.Scene is not { } scene)
            return;

        if (isIncluded)
        {
            var placement = new SceneDeviceConfig { DeviceId = member.DeviceId };

            scene.Devices.Add(placement);
            Devices.Add(NewDevice(placement));
        }
        else
        {
            scene.Devices.RemoveAll(d => d.DeviceId == member.DeviceId);

            var device = Devices.FirstOrDefault(d => d.DeviceId == member.DeviceId);

            if (device != null)
            {
                if (SelectedDevice == device)
                    SelectedDevice = null;

                Devices.Remove(device);
            }
        }

        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(SummaryText));
        OnSceneChanged();
    }

    /// <summary>
    /// В галерее выбрали эффект или поменяли его настройки.
    /// </summary>
    private void OnEditorChanged()
    {
        Editor.IsPlaying = true;

        // Выбрали эффект из галереи — сцена играет его, а не музыку
        if (_profile.Scene is { Effect.Kind: not ContentKind.Effect } scene)
        {
            scene.Effect.Kind = ContentKind.Effect;
            OnPropertyChanged(nameof(IsMusic));
            OnPropertyChanged(nameof(ContentTab));
        }

        OnPropertyChanged(nameof(SummaryText));
        OnSceneChanged();
    }

    /// <summary>
    /// Поменяли источник звука, режим, цвета или отклик музыки сцены.
    /// </summary>
    private void OnMusicChanged()
    {
        OnPropertyChanged(nameof(SummaryText));
        OnSceneChanged();
    }

    private void OnSceneChanged()
    {
        Render();
        _changed();
    }

    /// <summary>
    /// Цвета каждого устройства в текущий момент превью — тем же рендером и в том же пространстве, что на устройствах.
    /// Устройство со своим эффектом показывает его в своём пространстве; встроенный эффект показать нельзя — оно серое.
    /// </summary>
    private void Render()
    {
        if (_profile.Scene is not { } scene)
            return;

        var effect = EffectLibrary.FindOrSolid(scene.Effect.EffectId);
        var values = ValuesOf(scene.Effect, effect);
        var music = scene.Effect.Kind == ContentKind.Music ? MusicSettings.From(scene.Effect.Music) : null;

        foreach (var device in Devices)
        {
            if (scene.PlayedOwnEffect(device.Placement) is { } own)
            {
                device.Colors = own.Kind == ContentKind.Builtin
                    ? Enumerable.Repeat(BuiltinPreviewColor, device.Colors.Length).ToArray()
                    : RenderOwn(own, device.Own);

                continue;
            }

            var space = SceneSpace.Of(device.Own, device.Placement, scene.Spread, scene.Direction, device.Monitor);

            device.Colors = music != null ? _music.Render(music, space) : EffectRenderer.Render(effect, values, space, _time);
        }

        Rendered?.Invoke();
    }

    /// <summary>
    /// Свой эффект устройства из галереи в его собственном пространстве — так он играет и на устройстве.
    /// </summary>
    private RgbColor[] RenderOwn(ContentConfig own, DeviceGeometry geometry)
    {
        var effect = EffectLibrary.FindOrSolid(own.EffectId);

        return EffectRenderer.Render(effect, ValuesOf(own, effect), geometry, _time);
    }

    private static EffectValues ValuesOf(ContentConfig content, EffectDefinition effect)
    {
        return EffectValues.From(content.Effects.GetValueOrDefault(effect.Id));
    }
}
