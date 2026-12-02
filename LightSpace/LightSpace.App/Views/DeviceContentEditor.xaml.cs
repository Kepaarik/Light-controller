using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using LightSpace.App.ViewModels;

namespace LightSpace.App.Views;

/// <summary>
/// Эффект устройства в профиле или в сцене: вкладки «Мои · Контроллер» с эффектами приложения и встроенными
/// эффектами устройства.
/// </summary>
public partial class DeviceContentEditor : UserControl
{
    public DeviceContentEditor()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
    }

    /// <summary>
    /// Открыта вкладка того, что играет: встроенный эффект — «Контроллер», иначе «Мои».
    /// </summary>
    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is DeviceContentViewModel old)
            old.PropertyChanged -= OnContentChanged;

        if (e.NewValue is DeviceContentViewModel content)
        {
            content.PropertyChanged += OnContentChanged;
            ShowPlayingTab(content);
        }
    }

    private void OnContentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is DeviceContentViewModel content && e.PropertyName == nameof(DeviceContentViewModel.IsBuiltinPlaying))
            ShowPlayingTab(content);
    }

    private void ShowPlayingTab(DeviceContentViewModel content)
    {
        Tabs.SelectedIndex = content.IsBuiltinPlaying ? 1 : 0;
    }
}
