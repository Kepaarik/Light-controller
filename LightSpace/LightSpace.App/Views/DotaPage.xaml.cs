using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Страница «Dota 2»: подключение игры, цвета событий матча и профиль на время матча.
/// </summary>
public partial class DotaPage : UserControl
{
    public DotaPage()
    {
        InitializeComponent();

        // Полоски здоровья и маны движутся, только пока страница на экране
        IsVisibleChanged += (_, _) => (DataContext as DotaViewModel)?.SetVisible(IsVisible);
    }
}
