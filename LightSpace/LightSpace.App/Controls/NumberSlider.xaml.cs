using System.Windows;
using System.Windows.Controls;

namespace LightSpace.App.Controls;

/// <summary>
/// Ползунок выбора номера от 1 до <see cref="Maximum"/>; выбранный номер показан над ручкой.
/// </summary>
public partial class NumberSlider : UserControl
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(NumberSlider),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnValueChanged));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(NumberSlider), new PropertyMetadata(1.0, OnMaximumChanged));

    // Пока ползунку передаётся значение из кода, его изменения не считаются действием пользователя
    private bool _isSyncing;

    public NumberSlider()
    {
        InitializeComponent();

        Inner.SetResourceReference(ForegroundProperty, "AccentBrush");
    }

    /// <summary>
    /// Выбранный номер, с 1.
    /// </summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>
    /// Последний номер.
    /// </summary>
    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((NumberSlider)d).Sync();
    }

    private static void OnMaximumChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((NumberSlider)d).Sync();
    }

    /// <summary>
    /// Ползунок получает диапазон и значение; номер переезжает к ручке.
    /// </summary>
    private void Sync()
    {
        _isSyncing = true;
        Inner.Maximum = Math.Max(1, Maximum);
        Inner.Value = Value;
        _isSyncing = false;

        PlaceLabel();
    }

    private void OnInnerValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_isSyncing)
            Value = Inner.Value;

        PlaceLabel();
    }

    private void OnInnerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        PlaceLabel();
    }

    /// <summary>
    /// Номер — по центру над ручкой: ручка ходит по ширине ползунка без её собственной ширины.
    /// </summary>
    private void PlaceLabel()
    {
        NumberLabel.Text = ((int)Math.Round(Inner.Value)).ToString();
        NumberLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var thumb = (double)FindResource("SliderThumbSize");
        var range = Inner.Maximum - Inner.Minimum;
        var fraction = range > 0 ? (Inner.Value - Inner.Minimum) / range : 0;
        var center = thumb / 2 + fraction * Math.Max(0, Inner.ActualWidth - thumb);

        Canvas.SetLeft(NumberLabel, center - NumberLabel.DesiredSize.Width / 2);
    }
}
