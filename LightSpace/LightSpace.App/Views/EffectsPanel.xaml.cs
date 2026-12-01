using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Эффекты устройства, открытого в средней колонке: вкладки типов содержимого, эффекты таблетками и их настройки.
/// </summary>
public partial class EffectsPanel : UserControl
{
    public EffectsPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Поиск оставляет в списке эффекты, в названии которых есть набранный текст; выбор при этом не сбрасывается.
    /// </summary>
    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        var search = (TextBox)sender;
        var list = search == EffectSearch ? EffectList : BuiltinList;
        var text = search.Text.Trim();

        list.Items.Filter = text.Length == 0
            ? null
            : item => TitleOf(item).Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }

    private static string TitleOf(object item) => item switch
    {
        EffectTileViewModel effect => effect.Title,
        BuiltinTileViewModel builtin => builtin.Title,
        _ => ""
    };
}
