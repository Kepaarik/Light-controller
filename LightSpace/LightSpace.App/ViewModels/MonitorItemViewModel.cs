using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LightSpace.Core.Config;
using LightSpace.Engine.Sources;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Карточка монитора на странице «Мониторы»: какая лента его подсвечивает, как он повёрнут и как проложена лента.
/// </summary>
public sealed partial class MonitorItemViewModel : ObservableObject
{
    private readonly Action<MonitorItemViewModel> _deviceChanged;
    private readonly Action _changed;

    private MonitorDeviceOption _device;

    /// <summary>
    /// Увеличивается при каждой правке, чтобы схема ленты перерисовалась.
    /// </summary>
    [ObservableProperty]
    private int _layoutVersion;

    /// <summary>
    /// deviceChanged — у монитора сменилась лента (страница снимает её с других мониторов); changed — любая правка.
    /// </summary>
    public MonitorItemViewModel(MonitorInfo info, MonitorConfig config, IReadOnlyList<MonitorDeviceOption> devices,
        Action<MonitorItemViewModel> deviceChanged, Action changed)
    {
        Info = info;
        Config = config;
        Devices = devices;
        _deviceChanged = deviceChanged;
        _changed = changed;

        // Ленту, которой сейчас нет среди устройств, показываем как «Без ленты», но в настройках не стираем
        _device = devices.FirstOrDefault(d => d.Id == config.DeviceId) ?? devices[0];
    }

    public MonitorInfo Info { get; }

    public MonitorConfig Config { get; }

    /// <summary>
    /// Варианты ленты: «Без ленты» и все устройства.
    /// </summary>
    public IReadOnlyList<MonitorDeviceOption> Devices { get; }

    public IReadOnlyList<RotationOption> Rotations => RotationOption.All;

    public IReadOnlyList<StartOption> StartOptions => StartOption.All;

    public string Title => Info.IsPrimary ? $"Монитор {Info.Number} · основной" : $"Монитор {Info.Number}";

    public string Details =>
        $"{Info.Width}×{Info.Height}, в Windows — {(Info.Width >= Info.Height ? "альбомная" : "книжная")} ориентация";

    /// <summary>
    /// Название на вкладке монитора.
    /// </summary>
    public string ShortTitle => $"Монитор {Info.Number}";

    /// <summary>
    /// Подпись на вкладке монитора: основной он или дополнительный и его разрешение.
    /// </summary>
    public string TabDetails => $"{(Info.IsPrimary ? "Основной" : "Дополнительный")} · {Info.Width}×{Info.Height}";

    /// <summary>
    /// Разрешение монитора.
    /// </summary>
    public string ResolutionText => $"{Info.Width} × {Info.Height}";

    /// <summary>
    /// Вокруг монитора висит лента.
    /// </summary>
    public bool IsBound => Device.Id != null;

    /// <summary>
    /// Снять ленту с монитора: монитор остаётся без подсветки.
    /// </summary>
    [RelayCommand]
    private void Unbind()
    {
        Device = Devices[0];
    }

    public bool IsStartTopLeft
    {
        get => Layout.StartCorner == ScreenCorner.TopLeft;
        set => SetCorner(value, ScreenCorner.TopLeft);
    }

    public bool IsStartTopRight
    {
        get => Layout.StartCorner == ScreenCorner.TopRight;
        set => SetCorner(value, ScreenCorner.TopRight);
    }

    public bool IsStartBottomLeft
    {
        get => Layout.StartCorner == ScreenCorner.BottomLeft;
        set => SetCorner(value, ScreenCorner.BottomLeft);
    }

    public bool IsStartBottomRight
    {
        get => Layout.StartCorner == ScreenCorner.BottomRight;
        set => SetCorner(value, ScreenCorner.BottomRight);
    }

    /// <summary>
    /// Лента идёт от начального угла по часовой стрелке.
    /// </summary>
    public bool IsClockwise
    {
        get => Layout.IsClockwise;
        set
        {
            if (value)
                EditLayout(() => KeepSideCount(() => Layout.IsClockwise = true));
        }
    }

    /// <summary>
    /// Лента идёт от начального угла против часовой стрелки.
    /// </summary>
    public bool IsCounterClockwise
    {
        get => !Layout.IsClockwise;
        set
        {
            if (value)
                EditLayout(() => KeepSideCount(() => Layout.IsClockwise = false));
        }
    }

    /// <summary>
    /// Начальный угол словами.
    /// </summary>
    public string CornerText => Layout.StartCorner switch
    {
        ScreenCorner.TopLeft => "Верхний левый",
        ScreenCorner.TopRight => "Верхний правый",
        ScreenCorner.BottomRight => "Нижний правый",
        _ => "Нижний левый"
    };

    /// <summary>
    /// Направление ленты словами.
    /// </summary>
    public string DirectionText => Layout.IsClockwise ? "По часовой стрелке" : "Против часовой стрелки";

    /// <summary>
    /// Сколько сторон монитора занято лентой.
    /// </summary>
    public string SidesText => $"{UsedSides().Count()} / 4 стороны";

    /// <summary>
    /// Стороны в том порядке, в котором по ним идёт лента от начала: «1. Слева › 2. Сверху».
    /// </summary>
    public string SideOrderText
    {
        get
        {
            var used = UsedSides().ToHashSet();
            var sides = SidesFromStart().Where(used.Contains).ToList();

            return string.Join("  ›  ", sides.Select((side, i) => $"{i + 1}. {side}"));
        }
    }

    public bool IsOneSide
    {
        get => UsedSides().Count() == 1;
        set => SetSideCount(value, 1);
    }

    public bool IsTwoSides
    {
        get => UsedSides().Count() == 2;
        set => SetSideCount(value, 2);
    }

    public bool IsThreeSides
    {
        get => UsedSides().Count() == 3;
        set => SetSideCount(value, 3);
    }

    public bool IsFourSides
    {
        get => UsedSides().Count() == 4;
        set => SetSideCount(value, 4);
    }

    /// <summary>
    /// Все четыре стороны в том порядке, в котором по ним пошла бы лента от начального угла в выбранном направлении.
    /// </summary>
    private string[] SidesFromStart()
    {
        var order = Layout.IsClockwise
            ? new[] { "Слева", "Сверху", "Справа", "Снизу" }
            : new[] { "Слева", "Снизу", "Справа", "Сверху" };

        // Сторона, с которой лента начинается: от угла по выбранному направлению
        var first = (Layout.StartCorner, Layout.IsClockwise) switch
        {
            (ScreenCorner.BottomLeft, true) => "Слева",
            (ScreenCorner.BottomLeft, false) => "Снизу",
            (ScreenCorner.TopLeft, true) => "Сверху",
            (ScreenCorner.TopLeft, false) => "Слева",
            (ScreenCorner.TopRight, true) => "Справа",
            (ScreenCorner.TopRight, false) => "Сверху",
            (ScreenCorner.BottomRight, true) => "Снизу",
            _ => "Справа"
        };

        var start = Array.IndexOf(order, first);

        return Enumerable.Range(0, 4).Select(i => order[(start + i) % 4]).ToArray();
    }

    private void SetSideCount(bool isChosen, int count)
    {
        if (isChosen)
            EditLayout(() => UseSides(count));
    }

    /// <summary>
    /// Лента занимает count сторон подряд от начального угла.
    /// </summary>
    private void UseSides(int count)
    {
        var sides = SidesFromStart().Take(count).ToHashSet();

        Layout.UseLeft = sides.Contains("Слева");
        Layout.UseTop = sides.Contains("Сверху");
        Layout.UseRight = sides.Contains("Справа");
        Layout.UseBottom = sides.Contains("Снизу");
    }

    private IEnumerable<string> UsedSides()
    {
        if (UseLeft)
            yield return "Слева";

        if (UseTop)
            yield return "Сверху";

        if (UseRight)
            yield return "Справа";

        if (UseBottom)
            yield return "Снизу";
    }

    private void SetCorner(bool isChosen, ScreenCorner corner)
    {
        if (isChosen)
            EditLayout(() => KeepSideCount(() => Layout.StartCorner = corner));
    }

    /// <summary>
    /// Начало или направление сменили: лента занимает столько же сторон, но уже подряд от нового начала.
    /// </summary>
    private void KeepSideCount(Action edit)
    {
        var count = UsedSides().Count();

        edit();
        UseSides(count);
    }

    public MonitorDeviceOption Device
    {
        get => _device;
        set
        {
            // «Без ленты» при ненайденной ленте — тоже правка: она стирает ленту из настроек
            if (value == null || (value == _device && value.Id == Config.DeviceId))
                return;

            _device = value;
            Config.DeviceId = value.Id;
            OnPropertyChanged();
            _deviceChanged(this);
            NotifyLayout();
            OnPropertyChanged(nameof(DeviceText));
            OnPropertyChanged(nameof(HasLayout));
            OnPropertyChanged(nameof(LedCount));
            OnPropertyChanged(nameof(IsBound));
            _changed();
        }
    }

    public string DeviceText
    {
        get
        {
            if (Device.Id != null)
                return Device.LedCount switch
                {
                    null => $"{Device.Name} сейчас не подключена — раскладка появится, когда она найдётся",
                    0 => $"{Device.Name} светится средним цветом монитора",
                    _ => $"{Device.Name} берёт цвета краёв монитора по раскладке ниже"
                };

            return Config.DeviceId != null
                ? "Выбранная лента сейчас не найдена — подключите её"
                : "Монитор без подсветки";
        }
    }

    /// <summary>
    /// Раскладка по краям есть только у адресной ленты.
    /// </summary>
    public bool HasLayout => Device.LedCount > 0;

    public int LedCount => Device.LedCount ?? 0;

    public RotationOption Rotation
    {
        get => RotationOption.All.FirstOrDefault(r => r.Rotation == Config.Rotation) ?? RotationOption.All[0];
        set
        {
            if (value == null || value.Rotation == Config.Rotation)
                return;

            Config.Rotation = value.Rotation;
            OnPropertyChanged();
            OnPropertyChanged(nameof(PhysicalAspect));
            Edited();
        }
    }

    /// <summary>
    /// Отношение ширины к высоте монитора так, как он стоит на самом деле.
    /// </summary>
    public double PhysicalAspect => ScreenEdges.PhysicalAspect(Info.Width, Info.Height, Config.Rotation);

    public ScreenLayoutConfig Layout => Config.Layout;

    public bool IsViewedFromBack
    {
        get => Layout.IsViewedFromBack;
        set => EditLayout(() => Layout.IsViewedFromBack = value);
    }

    public bool IsViewedFromFront
    {
        get => !Layout.IsViewedFromBack;
        set => EditLayout(() => Layout.IsViewedFromBack = !value);
    }

    public bool UseLeft
    {
        get => Layout.UseLeft;
        set => EditLayout(() => Layout.UseLeft = value);
    }

    public bool UseTop
    {
        get => Layout.UseTop;
        set => EditLayout(() => Layout.UseTop = value);
    }

    public bool UseRight
    {
        get => Layout.UseRight;
        set => EditLayout(() => Layout.UseRight = value);
    }

    public bool UseBottom
    {
        get => Layout.UseBottom;
        set => EditLayout(() => Layout.UseBottom = value);
    }

    public int LeftCount
    {
        get => Layout.LeftCount;
        set => EditLayout(() => Layout.LeftCount = Math.Max(0, value));
    }

    public int TopCount
    {
        get => Layout.TopCount;
        set => EditLayout(() => Layout.TopCount = Math.Max(0, value));
    }

    public int RightCount
    {
        get => Layout.RightCount;
        set => EditLayout(() => Layout.RightCount = Math.Max(0, value));
    }

    public int BottomCount
    {
        get => Layout.BottomCount;
        set => EditLayout(() => Layout.BottomCount = Math.Max(0, value));
    }

    /// <summary>
    /// Сдвиг начала ленты в светодиодах; ползунок отдаёт дробное число.
    /// </summary>
    public double Offset
    {
        get => Layout.Offset;
        set => EditLayout(() => Layout.Offset = Math.Max(0, (int)Math.Round(value)));
    }

    /// <summary>
    /// Начало и направление ленты одним выбором; хранится в раскладке как угол и «по часовой».
    /// </summary>
    public StartOption? SelectedStart
    {
        get => StartOption.All.FirstOrDefault(o => o.Corner == Layout.StartCorner && o.IsClockwise == Layout.IsClockwise);
        set
        {
            if (value == null)
                return;

            EditLayout(() =>
            {
                Layout.StartCorner = value.Corner;
                Layout.IsClockwise = value.IsClockwise;
            });
        }
    }

    public string LayoutSummary
    {
        get
        {
            if (LedCount == 0)
                return "";

            var used = ScreenEdges.Build(Layout, LedCount, PhysicalAspect).Count(p => p != null);

            return used == LedCount
                ? $"Светодиодов на ленте: {LedCount}, все разложены по краям"
                : $"Светодиодов на ленте: {LedCount}, разложено по краям: {used} — остальные будут погашены";
        }
    }

    /// <summary>
    /// Лента ушла на другой монитор: этот остаётся без подсветки.
    /// </summary>
    public void ClearDevice()
    {
        _device = Devices[0];
        OnPropertyChanged(nameof(Device));
        OnPropertyChanged(nameof(DeviceText));
        OnPropertyChanged(nameof(HasLayout));
        OnPropertyChanged(nameof(LedCount));
        OnPropertyChanged(nameof(IsBound));
    }

    private void EditLayout(Action edit)
    {
        edit();
        NotifyLayout();
        Edited();
    }

    /// <summary>
    /// Все поля раскладки перечитываются: одна правка может менять сразу несколько (вид спереди и сзади, начало ленты).
    /// </summary>
    private void NotifyLayout()
    {
        OnPropertyChanged(nameof(IsViewedFromBack));
        OnPropertyChanged(nameof(IsViewedFromFront));
        OnPropertyChanged(nameof(UseLeft));
        OnPropertyChanged(nameof(UseTop));
        OnPropertyChanged(nameof(UseRight));
        OnPropertyChanged(nameof(UseBottom));
        OnPropertyChanged(nameof(LeftCount));
        OnPropertyChanged(nameof(TopCount));
        OnPropertyChanged(nameof(RightCount));
        OnPropertyChanged(nameof(BottomCount));
        OnPropertyChanged(nameof(Offset));
        OnPropertyChanged(nameof(SelectedStart));
        OnPropertyChanged(nameof(LayoutSummary));
        OnPropertyChanged(nameof(IsStartTopLeft));
        OnPropertyChanged(nameof(IsStartTopRight));
        OnPropertyChanged(nameof(IsStartBottomLeft));
        OnPropertyChanged(nameof(IsStartBottomRight));
        OnPropertyChanged(nameof(IsClockwise));
        OnPropertyChanged(nameof(IsCounterClockwise));
        OnPropertyChanged(nameof(CornerText));
        OnPropertyChanged(nameof(DirectionText));
        OnPropertyChanged(nameof(SidesText));
        OnPropertyChanged(nameof(SideOrderText));
        OnPropertyChanged(nameof(IsOneSide));
        OnPropertyChanged(nameof(IsTwoSides));
        OnPropertyChanged(nameof(IsThreeSides));
        OnPropertyChanged(nameof(IsFourSides));
    }

    /// <summary>
    /// Правка сразу уходит в подсветку и сохраняется; схема перерисовывается.
    /// </summary>
    private void Edited()
    {
        LayoutVersion++;
        OnPropertyChanged(nameof(LayoutSummary));
        _changed();
    }
}
