using System.Windows.Controls;
using System.Windows.Input;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Страница «Настройки»: свет, таймер, расписание, горячие клавиши, файл настроек и журнал.
/// </summary>
public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();

        // Текст журнала обновляется, только пока его вкладка на экране: окно в трее или другая страница — не обновляется
        LogPanel.IsVisibleChanged += (_, _) => (DataContext as SettingsViewModel)?.Log.SetVisible(LogPanel.IsVisible);
    }

    /// <summary>
    /// Enter сохраняет время в расписании, как уход из поля.
    /// </summary>
    private void OnTimeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            ((TextBox)sender).GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    /// <summary>
    /// Журнал прокручивается к последней строке.
    /// </summary>
    private void OnLogTextChanged(object sender, TextChangedEventArgs e)
    {
        ((TextBox)sender).ScrollToEnd();
    }
}
