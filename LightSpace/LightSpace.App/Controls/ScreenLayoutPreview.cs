using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Sources;

namespace LightSpace.App.Controls;

/// <summary>
/// Схема ленты на мониторе в его пропорциях: рамка монитора с подставкой, экран с названием, лента — сплошной линией
/// по занятым сторонам со стрелками направления, номера сторон по порядку и метка начала ленты.
/// </summary>
public sealed class ScreenLayoutPreview : FrameworkElement
{
    public static readonly DependencyProperty LayoutProperty = DependencyProperty.Register(
        nameof(Layout), typeof(ScreenLayoutConfig), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LedCountProperty = DependencyProperty.Register(
        nameof(LedCount), typeof(int), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Меняется при любой правке раскладки, чтобы схема перерисовалась.
    /// </summary>
    public static readonly DependencyProperty VersionProperty = DependencyProperty.Register(
        nameof(Version), typeof(int), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// Отношение ширины монитора к высоте так, как он стоит на самом деле.
    /// </summary>
    public static readonly DependencyProperty AspectProperty = DependencyProperty.Register(
        nameof(Aspect), typeof(double), typeof(ScreenLayoutPreview),
        new FrameworkPropertyMetadata(16.0 / 9, FrameworkPropertyMetadataOptions.AffectsRender));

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

    private static readonly Brush BezelFill = Freeze(new SolidColorBrush(Color.FromRgb(0x0E, 0x0F, 0x14)));
    private static readonly Pen BezelPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x5E, 0x6E))), 1.5));
    private static readonly Brush ScreenFill = Freeze(new SolidColorBrush(Color.FromRgb(0x18, 0x19, 0x22)));
    private static readonly Pen ScreenPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x2C, 0x2E, 0x3A))), 1));
    private static readonly Brush StandFill = Freeze(new SolidColorBrush(Color.FromRgb(0x2A, 0x2C, 0x36)));
    private static readonly Brush StripBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1C, 0xB5, 0xA5)));
    private static readonly Brush StartFill = Freeze(new SolidColorBrush(Color.FromRgb(0xC6, 0x9C, 0xFF)));
    private static readonly Brush MutedText = Freeze(new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0xA3)));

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

    protected override void OnRender(DrawingContext dc)
    {
        if (Aspect <= 0)
            return;

        // Под монитором — подставка: её высота входит в высоту схемы
        const double standShare = 0.16;
        var width = Math.Min(ActualWidth - EdgeSpace * 2, (ActualHeight - EdgeSpace * 2) / (1 + standShare) * Aspect);

        if (width <= 0)
            return;

        var height = width / Aspect;
        var standHeight = height * standShare;
        var monitor = new Rect((ActualWidth - width) / 2, (ActualHeight - height - standHeight) / 2, width, height);

        DrawStand(dc, monitor, standHeight);
        dc.DrawRoundedRectangle(BezelFill, BezelPen, monitor, 10, 10);

        var strip = Deflate(monitor, 9);
        var screen = Deflate(monitor, 26);

        dc.DrawRoundedRectangle(ScreenFill, ScreenPen, screen, 8, 8);

        var titleSize = Math.Clamp(screen.Height / 9, 12, 22);
        var center = new Point(screen.X + screen.Width / 2, screen.Y + screen.Height / 2);

        DrawText(dc, Title, center + new Vector(0, -titleSize * 0.45), titleSize, Brushes.White, FontWeights.Bold);
        DrawText(dc, Subtitle, center + new Vector(0, titleSize * 0.75), 12, MutedText, FontWeights.Normal);

        if (Layout == null || LedCount <= 0)
            return;

        DrawStrip(dc, strip, monitor);
    }

    /// <summary>
    /// Лента: сплошная линия по каждой занятой стороне, стрелка направления посередине, номер стороны снаружи
    /// и метка первого светодиода.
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

        // Начало ленты: метка на первом светодиоде
        if (sides.Count > 0)
        {
            var start = sides[0].First;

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
            new Typeface((FontFamily)FindResource(weight == FontWeights.Bold ? "FontDisplay" : "FontText"), FontStyles.Normal, weight, FontStretches.Normal),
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
