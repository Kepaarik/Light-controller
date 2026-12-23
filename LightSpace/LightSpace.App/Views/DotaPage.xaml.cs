using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Dota 2, открытая в разделе «Игры»: здоровье, мана и цвета событий матча.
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
