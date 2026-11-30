using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Страница «Настройки»: подсветка, частота кадров, переходы, автозапуск и трей.
/// </summary>
public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();

        // Текст журнала обновляется, только пока страница на экране: окно в трее или другая страница — не обновляется
        IsVisibleChanged += (_, _) => (DataContext as SettingsViewModel)?.Log.SetVisible(IsVisible);
    }

    /// <summary>
    /// Журнал прокручивается к последней строке.
    /// </summary>
    private void OnLogTextChanged(object sender, TextChangedEventArgs e)
    {
        ((TextBox)sender).ScrollToEnd();
    }
}
