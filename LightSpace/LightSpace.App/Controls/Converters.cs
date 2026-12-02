using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace LightSpace.App.Controls;

/// <summary>
/// Обратное логическое значение: true ↔ false.
/// </summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public static readonly InverseBooleanConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is not true;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is not true;
    }
}

/// <summary>
/// Показывает элемент, только когда значение равно параметру: страница видна, когда выбрана её вкладка.
/// Параметр — имя значения перечисления.
/// </summary>
public sealed class EqualsToVisibilityConverter : IValueConverter
{
    public static readonly EqualsToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var matches = value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

        return matches ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }
}

/// <summary>
/// Показывает элемент, когда значение true; иначе убирает его из раскладки.
/// </summary>
public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public static readonly BooleanToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is Visibility.Visible;
    }
}

/// <summary>
/// Показывает элемент, когда значение false; иначе убирает его из раскладки. Например, пустое состояние, пока список пуст.
/// </summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public static readonly InverseBooleanToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is not Visibility.Visible;
    }
}

/// <summary>
/// Скругление, не больше половины высоты элемента: «таблетка» получается с ровными полукруглыми краями, а не овалом.
/// Одно значение — высота элемента, скругление — в параметре; несколько значений — скругление и высота.
/// </summary>
public sealed class PillRadiusConverter : IValueConverter, IMultiValueConverter
{
    public static readonly PillRadiusConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Clamp(parameter as CornerRadius? ?? default, value as double? ?? 0);
    }

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var radius = values.Length > 0 && values[0] is CornerRadius corners ? corners : default;
        var height = values.Length > 1 && values[1] is double h ? h : 0;

        return Clamp(radius, height);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return Binding.DoNothing;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        return Array.Empty<object>();
    }

    private static CornerRadius Clamp(CornerRadius radius, double height)
    {
        // Пока элемент не измерен, высота неизвестна — скругление как задано
        if (height <= 0)
            return radius;

        var half = height / 2;

        return new CornerRadius(
            Math.Min(radius.TopLeft, half),
            Math.Min(radius.TopRight, half),
            Math.Min(radius.BottomRight, half),
            Math.Min(radius.BottomLeft, half));
    }
}
