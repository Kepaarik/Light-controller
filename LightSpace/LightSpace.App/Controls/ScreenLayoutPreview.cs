using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LightSpace.Core.Config;
using LightSpace.Engine.Sources;

namespace LightSpace.App.Controls;

/// <summary>
/// Схема ленты на мониторе в его пропорциях: рамка монитора с подставкой, экран с названием, лента — сплошной линией
/// по занятым сторонам со стрелками направления, номера сторон по порядку и метка начала ленты.
/// Щелчок по стороне занимает или освобождает её, щелчок по кружку в углу переносит туда начало ленты.
/// </summary>
public sealed class ScreenLayoutPreview : Panel
{
    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
        nameof(Layout), typeof(ScreenLayoutConfig), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnLayoutEdited));

    public static readonly DependencyProperty LedCountProperty = DependencyProperty.Register(
        nameof(LedCount), typeof(int), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, OnLayoutEdited));

    /// <summary>
    /// Меняется при любой правке раскладки, чтобы схема перерисовалась.
    /// </summary>
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(
        nameof(Version), typeof(int), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, OnLayoutEdited));

    /// <summary>
    /// Занять или освободить сторону; параметр — ScreenSide.
    /// </summary>
    public static readonly DependencyProperty SideCommandProperty = DependencyProperty.Register(
        nameof(SideCommand), typeof(ICommand), typeof(ScreenLayoutPreview),
        new PropertyMetadata(null, OnCommandChanged));

    /// <summary>
    /// Начать ленту с угла; параметр — ScreenCorner. Углы, с которых начать нельзя, на схеме не видны.
    /// </summary>
    public static readonly DependencyProperty StartCommandProperty = DependencyProperty.Register(
        nameof(StartCommand), typeof(ICommand), typeof(ScreenLayoutPreview),
        new PropertyMetadata(null, OnCommandChanged));

    /// <summary>
    /// Отношение ширины монитора к высоте так, как он стоит на самом деле.
    /// </summary>
    public static readonly DependencyProperty AspectProperty = DependencyProperty.Register(
        nameof(Aspect), typeof(double), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(16.0 / 9, FrameworkPropertyMetadataOptions.AffectsArrange | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Крупная надпись посередине экрана — название монитора.
    /// </summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Надпись под названием — лента монитора.
    /// </summary>
    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    // Поле вокруг монитора под номера сторон
    private const double EdgeSpace = 34;

    // Насколько лента отступает от края монитора внутрь
    private const double StripInset = 9;

    // Ширина полосы вдоль стороны, по которой можно щёлкнуть, и размер кружка начала в углу
    private const double SideButtonSize = 28;
    private const double CornerButtonSize = 24;

    private static readonly Brush BezelFill = Freeze(new SolidColorBrush(Color.FromRgb(0x0F, 0x0F, 0x10)));
    private static readonly Pen BezelPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x5A, 0x60))), 1.5));
    private static readonly Brush ScreenFill = Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x15)));
    private static readonly Pen ScreenPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2F))), 1));
    private static readonly Brush StandFill = Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x2F)));
    private static readonly Brush StripBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8)));
    private static readonly Pen FreeSidePen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3E))), 2) { DashStyle = Freeze(new DashStyle(new double[] { 3, 3 }, 0)) });
    private static readonly Brush StartFill = Freeze(new SolidColorBrush(Color.FromRgb(0xC6, 0x9C, 0xFF)));
    private static readonly Brush MutedText = Freeze(new SolidColorBrush(Color.FromRgb(0x85, 0x85, 0x8B)));

    private readonly Button[] _sideButtons;
    private readonly Button[] _cornerButtons;

    public ScreenLayoutPreview()
    {
        _sideButtons =
        [
            AddButton("LayoutSideButton", ScreenSide.Left, "Левая сторона"),
            AddButton("LayoutSideButton", ScreenSide.Top, "Верхняя сторона"),
            AddButton("LayoutSideButton", ScreenSide.Right, "Правая сторона"),
            AddButton("LayoutSideButton", ScreenSide.Bottom, "Нижняя сторона")
        ];

        _cornerButtons =
        [
            AddButton("LayoutCornerButton", ScreenCorner.TopLeft, "Начать с верхнего левого угла"),
            AddButton("LayoutCornerButton", ScreenCorner.TopRight, "Начать с верхнего правого угла"),
            AddButton("LayoutCornerButton", ScreenCorner.BottomRight, "Начать с нижнего правого угла"),
            AddButton("LayoutCornerButton", ScreenCorner.BottomLeft, "Начать с нижнего левого угла")
        ];

        UpdateButtons();
    }

    public ICommand? SideCommand
    {
        get => (ICommand?)GetValue(SideCommandProperty);
        set => SetValue(SideCommandProperty, value);
    }

    public ICommand? StartCommand
    {
        get => (ICommand?)GetValue(StartCommandProperty);
        set => SetValue(StartCommandProperty, value);
    }

    private Button AddButton(string style, object parameter, string name)
    {
        var button = new Button { CommandParameter = parameter, ToolTip = name };

        button.SetResourceReference(StyleProperty, style);
        AutomationProperties.SetName(button, name);
        Children.Add(button);

        return button;
    }

    private static void OnCommandChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var preview = (ScreenLayoutPreview)d;

        foreach (var button in preview._sideButtons)
            button.Command = preview.SideCommand;

        foreach (var button in preview._cornerButtons)
            button.Command = preview.StartCommand;
    }

    private static void OnLayoutEdited(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ScreenLayoutPreview)d).UpdateButtons();
    }

    /// <summary>
    /// Кнопки на схеме есть, только пока есть лента с раскладкой; подсказка стороны говорит, что сделает щелчок.
    /// </summary>
    private void UpdateButtons()
    {
        var visibility = Layout != null && LedCount > 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (Button button in Children)
            button.Visibility = visibility;

        foreach (var button in _sideButtons)
        {
            var name = AutomationProperties.GetName(button);

            button.ToolTip = IsUsed((ScreenSide)button.CommandParameter) ? $"{name}: убрать ленту" : $"{name}: занять лентой";
            AutomationProperties.SetItemStatus(button, IsUsed((ScreenSide)button.CommandParameter) ? "Занята лентой" : "Свободна");
        }
    }

    private bool IsUsed(ScreenSide side)
    {
        return Layout != null && side switch
        {
            ScreenSide.Left => Layout.UseLeft,
            ScreenSide.Top => Layout.UseTop,
            ScreenSide.Right => Layout.UseRight,
            _ => Layout.UseBottom
        };
    }

    public ScreenLayoutConfig? Layout
    {
        get => (ScreenLayoutConfig?)GetValue(LayoutProperty);
        set => SetValue(LayoutProperty, value);
    }

    public int LedCount
    {
        get => (int)GetValue(LedCountProperty);
        set => SetValue(LedCountProperty, value);
    }

    public int Version
    {
        get => (int)GetValue(VersionProperty);
        set => SetValue(VersionProperty, value);
    }

    public double Aspect
    {
        get => (double)GetValue(AspectProperty);
        set => SetValue(AspectProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    /// <summary>
    /// Место монитора на схеме размера size и высота подставки под ним; null — схеме не хватает места.
    /// </summary>
    private (Rect Monitor, double StandHeight)? Place(Size size)
    {
        if (Aspect <= 0)
            return null;

        // Под монитором — подставка: её высота входит в высоту схемы
        const double standShare = 0.16;
        var width = Math.Min(size.Width - EdgeSpace * 2, (size.Height - EdgeSpace * 2) / (1 + standShare) * Aspect);

        if (width <= 0)
            return null;

        var height = width / Aspect;
        var standHeight = height * standShare;

        return (new Rect((size.Width - width) / 2, (size.Height - height - standHeight) / 2, width, height), standHeight);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in Children)
            child.Measure(availableSize);

        // Схема занимает всё место, которое ей дали
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Place(finalSize) is not { } place)
        {
            foreach (UIElement child in Children)
                child.Arrange(new Rect());

            return finalSize;
        }

        var strip = Deflate(place.Monitor, StripInset);

        // Полоса вдоль стороны не доходит до углов: там кружки начала
        var length = new Size(Math.Max(0, strip.Width - CornerButtonSize * 1.5), Math.Max(0, strip.Height - CornerButtonSize * 1.5));

        foreach (var button in _sideButtons)
        {
            var (from, to) = SideLine((ScreenSide)button.CommandParameter, strip);
            var size = from.X == to.X ? new Size(SideButtonSize, length.Height) : new Size(length.Width, SideButtonSize);

            button.Arrange(Around(from + (to - from) / 2, size));
        }

        Point[] corners = [strip.TopLeft, strip.TopRight, strip.BottomRight, strip.BottomLeft];

        foreach (var button in _cornerButtons)
            button.Arrange(Around(corners[(int)(ScreenCorner)button.CommandParameter], new Size(CornerButtonSize, CornerButtonSize)));

        return finalSize;
    }

    private static Rect Around(Point center, Size size)
    {
        return new Rect(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Place(RenderSize) is not { } place)
            return;

        var (monitor, standHeight) = place;

        DrawStand(dc, monitor, standHeight);
        dc.DrawRoundedRectangle(BezelFill, BezelPen, monitor, 10, 10);

        var strip = Deflate(monitor, StripInset);
        var screen = Deflate(monitor, 26);

        dc.DrawRoundedRectangle(ScreenFill, ScreenPen, screen, 8, 8);

        var titleSize = Math.Clamp(screen.Height / 9, 12, 22);
        var center = new Point(screen.X + screen.Width / 2, screen.Y + screen.Height / 2);

        DrawText(dc, Title, center + new Vector(0, -titleSize * 0.45), titleSize, Brushes.White, FontWeights.Medium);
        DrawText(dc, Subtitle, center + new Vector(0, titleSize * 0.75), 12, MutedText, FontWeights.Normal);

        if (Layout == null || LedCount <= 0)
            return;

        DrawStrip(dc, strip, monitor);
    }

    /// <summary>
    /// Лента: сплошная линия по каждой занятой стороне, стрелка направления посередине, номер стороны снаружи
    /// и метка начала ленты.
    /// </summary>
    private void DrawStrip(DrawingContext dc, Rect strip, Rect monitor)
    {
        var points = ScreenEdges.Build(Layout!, LedCount, Aspect);
        var sides = new List<(ScreenSide Side, Point First, Point Last)>();

        foreach (var point in points)
        {
            if (point is not { } led)
                continue;

            var position = OnEdge(led, strip);

            if (sides.Count > 0 && sides[^1].Side == led.Side)
                sides[^1] = (led.Side, sides[^1].First, position);
            else
                sides.Add((led.Side, position, position));
        }

        // Свободная сторона — пунктиром: её тоже можно занять
        foreach (var side in Enum.GetValues<ScreenSide>().Where(side => !IsUsed(side)))
        {
            var (from, to) = SideLine(side, strip);

            dc.DrawLine(FreeSidePen, from, to);
        }

        var stripPen = new Pen(StripBrush, 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        var arrowPen = new Pen(BezelFill, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

        for (var i = 0; i < sides.Count; i++)
        {
            var (side, first, last) = sides[i];
            var (from, to) = SideLine(side, strip);

            dc.DrawLine(stripPen, from, to);

            // Стрелка показывает, куда лента идёт по стороне
            var direction = last - first;

            if (direction.Length > 0.5)
            {
                direction.Normalize();

                var middle = from + (to - from) / 2;
                var tip = middle + direction * 10;
                var normal = new Vector(-direction.Y, direction.X);

                dc.DrawLine(arrowPen, middle - direction * 10, tip);
                dc.DrawLine(arrowPen, tip, tip - direction * 5 + normal * 4);
                dc.DrawLine(arrowPen, tip, tip - direction * 5 - normal * 4);
            }

            DrawText(dc, (i + 1).ToString(CultureInfo.InvariantCulture), NumberPlace(side, monitor), 16, StripBrush, FontWeights.Normal);
        }

        // Начало ленты: метка в углу, откуда она идёт; сдвинутое начало — на первом светодиоде
        if (sides.Count > 0)
        {
            var (from, to) = SideLine(sides[0].Side, strip);
            var first = sides[0].First;
            var start = Layout!.Offset != 0 ? first : (first - from).Length <= (first - to).Length ? from : to;

            dc.DrawEllipse(StartFill, new Pen(BezelFill, 2), start, 8, 8);
            dc.DrawEllipse(BezelFill, null, start, 3, 3);
        }
    }

    private static void DrawStand(DrawingContext dc, Rect monitor, double standHeight)
    {
        var neckWidth = monitor.Width * 0.1;
        var neck = new Rect(monitor.X + (monitor.Width - neckWidth) / 2, monitor.Bottom, neckWidth, standHeight * 0.85);
        var baseWidth = monitor.Width * 0.24;

        dc.DrawRectangle(BezelFill, BezelPen, neck);
        dc.DrawRoundedRectangle(StandFill, null,
            new Rect(monitor.X + (monitor.Width - baseWidth) / 2, neck.Bottom - 2, baseWidth, 4), 2, 2);
    }

    /// <summary>
    /// Отрезок стороны, по которой идёт лента.
    /// </summary>
    private static (Point From, Point To) SideLine(ScreenSide side, Rect strip)
    {
        return side switch
        {
            ScreenSide.Left => (strip.TopLeft, strip.BottomLeft),
            ScreenSide.Right => (strip.TopRight, strip.BottomRight),
            ScreenSide.Top => (strip.TopLeft, strip.TopRight),
            _ => (strip.BottomLeft, strip.BottomRight)
        };
    }

    /// <summary>
    /// Место номера стороны — снаружи монитора напротив середины стороны.
    /// </summary>
    private static Point NumberPlace(ScreenSide side, Rect monitor)
    {
        const double gap = 18;

        return side switch
        {
            ScreenSide.Left => new Point(monitor.Left - gap, monitor.Y + monitor.Height / 2),
            ScreenSide.Right => new Point(monitor.Right + gap, monitor.Y + monitor.Height / 2),
            ScreenSide.Top => new Point(monitor.X + monitor.Width / 2, monitor.Top - gap),
            _ => new Point(monitor.X + monitor.Width / 2, monitor.Bottom + gap)
        };
    }

    /// <summary>
    /// Переводит место светодиода в точку на линии ленты.
    /// </summary>
    private static Point OnEdge(LedPoint point, Rect strip)
    {
        var x = strip.X + point.X * strip.Width;
        var y = strip.Y + point.Y * strip.Height;

        return point.Side switch
        {
            ScreenSide.Left => new Point(strip.Left, y),
            ScreenSide.Right => new Point(strip.Right, y),
            ScreenSide.Top => new Point(x, strip.Top),
            _ => new Point(x, strip.Bottom)
        };
    }

    private static Rect Deflate(Rect rect, double inset)
    {
        return new Rect(rect.X + inset, rect.Y + inset, Math.Max(0, rect.Width - inset * 2), Math.Max(0, rect.Height - inset * 2));
    }

    private void DrawText(DrawingContext dc, string text, Point center, double size, Brush brush, FontWeight weight)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface((FontFamily)FindResource(weight == FontWeights.Medium ? "FontDisplay" : "FontText"), FontStyles.Normal, weight, FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        dc.DrawText(formatted, new Point(center.X - formatted.Width / 2, center.Y - formatted.Height / 2));
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
