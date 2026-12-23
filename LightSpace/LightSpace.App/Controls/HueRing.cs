using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LightSpace.Core;

namespace LightSpace.App.Controls;

/// <summary>
/// Кольцо оттенка: все оттенки по кругу, ноль сверху, дальше по часовой стрелке. Ручка стоит на выбранном оттенке,
/// её можно тащить по кольцу или щёлкнуть по кольцу в нужном месте. Середина кольца свободна под содержимое.
/// </summary>
public sealed class HueRing : FrameworkElement
{
    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue),
        typeof(double),
        typeof(HueRing),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThumbBrushProperty = DependencyProperty.Register(
        nameof(ThumbBrush),
        typeof(Brush),
        typeof(HueRing),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThumbStrokeProperty = DependencyProperty.Register(
        nameof(ThumbStroke),
        typeof(Brush),
        typeof(HueRing),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HoleBrushProperty = DependencyProperty.Register(
        nameof(HoleBrush),
        typeof(Brush),
        typeof(HueRing),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    // Толщина кольца — доля радиуса, как у кольца в макете
    private const double RingShare = 0.28;

    // Насыщенность и яркость цветов кольца: яркие, но не кислотные
    private const double RingSaturation = 0.68;

    // На сколько градусов одно нажатие стрелки крутит оттенок
    private const double KeyStep = 5;

    private BitmapSource? _ring;
    private int _ringSize;
    private bool _isDragging;

    public HueRing()
    {
        Cursor = Cursors.Hand;
        Focusable = true;

        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        LostMouseCapture += (_, _) => _isDragging = false;
    }

    /// <summary>
    /// Выбранный оттенок, 0–360°.
    /// </summary>
    public double Hue
    {
        get => (double)GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    /// <summary>
    /// Заливка ручки — выбранный цвет.
    /// </summary>
    public Brush ThumbBrush
    {
        get => (Brush)GetValue(ThumbBrushProperty);
        set => SetValue(ThumbBrushProperty, value);
    }

    /// <summary>
    /// Обводка ручки — цвет того, что под кольцом, чтобы ручка отделялась от кольца.
    /// </summary>
    public Brush ThumbStroke
    {
        get => (Brush)GetValue(ThumbStrokeProperty);
        set => SetValue(ThumbStrokeProperty, value);
    }

    /// <summary>
    /// Заливка середины кольца: перекрывает то, что под кольцом, например свечение; null — середина прозрачна.
    /// </summary>
    public Brush? HoleBrush
    {
        get => (Brush?)GetValue(HoleBrushProperty);
        set => SetValue(HoleBrushProperty, value);
    }

    private double Radius => Math.Min(ActualWidth, ActualHeight) / 2;

    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    protected override Size MeasureOverride(Size availableSize)
    {
        // Кольцо квадратное: сторона — меньшая из доступных
        var side = Math.Min(availableSize.Width, availableSize.Height);

        if (double.IsInfinity(side))
            side = 0;

        return new Size(side, side);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var radius = Radius;

        if (radius <= 0)
            return;

        var center = Center;
        var scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var size = (int)Math.Round(radius * 2 * scale);

        if (_ring == null || _ringSize != size)
        {
            _ring = RenderRing(size);
            _ringSize = size;
        }

        // Середина — чуть заходит под кольцо, чтобы между ними не просвечивал край
        if (HoleBrush != null)
        {
            var hole = radius * (1 - RingShare) + 1;

            drawing.DrawEllipse(HoleBrush, null, center, hole, hole);
        }

        drawing.DrawImage(_ring, new Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2));

        // Ручка — пустое колечко посреди толщины кольца, на выбранном оттенке
        var thickness = radius * RingShare;
        var thumbRadius = Math.Max(6, thickness * 0.17);
        var angle = Hue * Math.PI / 180;
        var distance = radius - thickness / 2;
        var thumb = new Point(center.X + Math.Sin(angle) * distance, center.Y - Math.Cos(angle) * distance);

        drawing.DrawEllipse(ThumbBrush, new Pen(ThumbStroke, Math.Max(2.5, thumbRadius * 0.4)), thumb, thumbRadius, thumbRadius);
    }

    /// <summary>
    /// Стрелки крутят оттенок: вправо и вверх — по часовой стрелке, влево и вниз — обратно.
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = e.Key switch
        {
            Key.Right or Key.Up => KeyStep,
            Key.Left or Key.Down => -KeyStep,
            _ => 0
        };

        if (step == 0)
        {
            base.OnKeyDown(e);
            return;
        }

        SetCurrentValue(HueProperty, (Math.Round(Hue) + step + 360) % 360);
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!IsEnabled)
            return;

        _isDragging = true;
        CaptureMouse();
        PickAt(e.GetPosition(this));

        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_isDragging)
            PickAt(e.GetPosition(this));
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        _isDragging = false;
        ReleaseMouseCapture();
    }

    private void PickAt(Point position)
    {
        var dx = position.X - Center.X;
        var dy = position.Y - Center.Y;

        if (dx == 0 && dy == 0)
            return;

        // Ноль сверху, угол растёт по часовой стрелке
        var hue = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;

        SetCurrentValue(HueProperty, Math.Round(hue));
    }

    private static WriteableBitmap RenderRing(int size)
    {
        var pixels = new byte[size * size * 4];
        var outer = size / 2.0;
        var inner = outer * (1 - RingShare);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x + 0.5 - outer;
                var dy = y + 0.5 - outer;
                var distance = Math.Sqrt(dx * dx + dy * dy);

                // Мягкие края на один пиксель снаружи и внутри
                var alpha = Math.Clamp(Math.Min(outer - distance, distance - inner), 0, 1);

                if (alpha <= 0)
                    continue;

                var hue = (Math.Atan2(dx, -dy) * 180 / Math.PI + 360) % 360;
                var color = RgbColor.FromHsv(hue, RingSaturation, 1);
                var i = (y * size + x) * 4;

                // Формат Pbgra32 требует цвет, уже умноженный на прозрачность
                pixels[i] = (byte)(color.B * alpha);
                pixels[i + 1] = (byte)(color.G * alpha);
                pixels[i + 2] = (byte)(color.R * alpha);
                pixels[i + 3] = (byte)(255 * alpha);
            }
        }

        var bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);

        bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
        bitmap.Freeze();

        return bitmap;
    }
}
