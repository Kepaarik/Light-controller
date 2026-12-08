using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Эффекты группы: эффект из галереи или музыка, которые играют все устройства группы, и их настройки.
/// </summary>
public partial class GroupEffectsPanel : UserControl
{
    public GroupEffectsPanel()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Поиск оставляет в списке эффекты, в названии которых есть набранный текст; выбор при этом не сбрасывается.
    /// </summary>
    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        var text = EffectSearch.Text.Trim();

        EffectList.Items.Filter = text.Length == 0
            ? null
            : item => item is EffectTileViewModel effect && effect.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase);
    }
}
