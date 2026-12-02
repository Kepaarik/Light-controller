using System.Windows;
using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Редактор содержимого-эффекта: поиск, эффекты таблетками и настройки выбранного эффекта.
/// </summary>
public partial class EffectEditor : UserControl
{
    public static readonly DependencyProperty ShowsSettingsProperty =
        DependencyProperty.Register(nameof(ShowsSettings), typeof(bool), typeof(EffectEditor), new PropertyMetadata(true));

    public EffectEditor()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Показываются ли настройки выбранного эффекта под галереей.
    /// </summary>
    public bool ShowsSettings
    {
        get => (bool)GetValue(ShowsSettingsProperty);
        set => SetValue(ShowsSettingsProperty, value);
    }

    /// <summary>
    /// Поиск оставляет в списке эффекты, в названии которых есть набранный текст; выбор при этом не сбрасывается.
    /// </summary>
    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        var text = Search.Text.Trim();

        EffectList.Items.Filter = text.Length == 0
            ? null
            : item => item is EffectTileViewModel tile && tile.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }
}
