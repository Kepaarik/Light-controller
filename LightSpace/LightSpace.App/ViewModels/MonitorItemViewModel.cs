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

    /// <summary>
    /// Название на вкладке монитора.
    /// </summary>
    public string ShortTitle => $"Монитор {Info.Number}";

    /// <summary>
    /// Подпись на вкладке монитора: основной он или дополнительный и его разрешение.
    /// </summary>
    public string TabDetails => $"{(Info.IsPrimary ? "Основной" : "Дополнительный")} · {Info.Width}×{Info.Height}";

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

    /// <summary>
    /// Лента идёт от начала по часовой стрелке.
    /// </summary>
    public bool IsClockwise
    {
        get => Layout.IsClockwise;
        set => SetDirection(value, isClockwise: true);
    }

    /// <summary>
    /// Лента идёт от начала против часовой стрелки.
    /// </summary>
    public bool IsCounterClockwise
    {
        get => !Layout.IsClockwise;
        set => SetDirection(value, isClockwise: false);
    }

    private void SetDirection(bool isChosen, bool isClockwise)
    {
        if (!isChosen || Layout.IsClockwise == isClockwise)
            return;

        EditLayout(() =>
        {
            Layout.IsClockwise = isClockwise;
            MoveStartToEnd();
        });
    }

    /// <summary>
    /// Занята ли лентой каждая сторона. Порядок — как у углов, по часовой стрелке: сторона i лежит между углом i и углом i + 1.
    /// </summary>
    private bool[] UsedSides => [Layout.UseTop, Layout.UseRight, Layout.UseBottom, Layout.UseLeft];

    /// <summary>
    /// Занимает сторону монитора лентой или освобождает её.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanToggleSide))]
    private void ToggleSide(ScreenSide side)
    {
        EditLayout(() =>
        {
            switch (side)
            {
                case ScreenSide.Left:
                    Layout.UseLeft = !Layout.UseLeft;
                    break;
                case ScreenSide.Top:
                    Layout.UseTop = !Layout.UseTop;
                    break;
                case ScreenSide.Right:
                    Layout.UseRight = !Layout.UseRight;
                    break;
                default:
                    Layout.UseBottom = !Layout.UseBottom;
                    break;
            }

            MoveStartToEnd();
        });
    }

    /// <summary>
    /// Последнюю занятую сторону не освободить: ленте негде было бы лежать.
    /// </summary>
    private bool CanToggleSide(ScreenSide side)
    {
        // ScreenSide считается от левой стороны, а UsedSides — от верхней
        return UsedSides.Count(isUsed => isUsed) > 1 || !UsedSides[((int)side + 3) % 4];
    }

    /// <summary>
    /// Переносит начало ленты в угол corner. Занятые стороны остаются прежними, а направление — то, в котором лента
    /// из этого угла по ним пройдёт.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStartAt))]
    private void StartAt(ScreenCorner corner)
    {
        EditLayout(() =>
        {
            if (!UsedSides.All(isUsed => isUsed))
                Layout.IsClockwise = UsedSides[(int)corner];

            Layout.StartCorner = corner;
        });
    }

    /// <summary>
    /// Лента может начинаться в углу, если в нём её конец; лента вокруг всего монитора — в любом углу.
    /// </summary>
    private bool CanStartAt(ScreenCorner corner)
    {
        return corner != Layout.StartCorner && (UsedSides.All(isUsed => isUsed) || IsStripEnd((int)corner));
    }

    // Из двух сторон, которые сходятся в углу, занята одна
    private bool IsStripEnd(int corner) => UsedSides[corner] != UsedSides[(corner + 3) % 4];

    /// <summary>
    /// Стороны или направление сменились: начало переезжает в ближайший по ходу ленты угол, с которого она теперь начинается.
    /// </summary>
    private void MoveStartToEnd()
    {
        var used = UsedSides;

        // Заняты все стороны или ни одной: концов у ленты нет
        if (used.Distinct().Count() == 1)
            return;

        var step = Layout.IsClockwise ? 1 : 3;
        var corner = (int)Layout.StartCorner;

        // Первая сторона из угла: по часовой стрелке — с его номером, против — предыдущая
        while (!IsStripEnd(corner) || !used[Layout.IsClockwise ? corner : (corner + 3) % 4])
            corner = (corner + step) % 4;

        Layout.StartCorner = (ScreenCorner)corner;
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
                    0 => $"Включите в эффектах вкладку «Экран»: {Device.Name} будет светиться средним цветом монитора",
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
        OnPropertyChanged(nameof(LeftCount));
        OnPropertyChanged(nameof(TopCount));
        OnPropertyChanged(nameof(RightCount));
        OnPropertyChanged(nameof(BottomCount));
        OnPropertyChanged(nameof(Offset));
        OnPropertyChanged(nameof(LayoutSummary));
        OnPropertyChanged(nameof(IsClockwise));
        OnPropertyChanged(nameof(IsCounterClockwise));
        ToggleSideCommand.NotifyCanExecuteChanged();
        StartAtCommand.NotifyCanExecuteChanged();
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
