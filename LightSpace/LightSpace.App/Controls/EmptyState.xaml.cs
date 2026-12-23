using System.Windows;
using System.Windows.Controls;

namespace LightSpace.App.Controls;

/// <summary>
/// Пустое состояние страницы или панели: что здесь будет и что сделать, чтобы это появилось.
/// </summary>
public partial class EmptyState : UserControl
{
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(EmptyState), new PropertyMetadata(""));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(EmptyState), new PropertyMetadata(""));

    public EmptyState()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Символ большого значка из Segoe Fluent Icons.
    /// </summary>
    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }
}
