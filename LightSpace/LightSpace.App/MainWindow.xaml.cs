using System.Windows;
using System.Windows.Controls;
using LightSpace.App.Services;
using LightSpace.App.ViewModels;

namespace LightSpace.App;

/// <summary>
/// Главное окно приложения: три колонки — устройства, открытое устройство, сцены и эффекты; разделы открываются
/// поверх колонок.
/// </summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        Dialogs.Host = Modal;

        // Окно сплошное: тёмная системная рамка без стекла
        SourceInitialized += (_, _) => WindowBackdrop.Apply(this, false);
        StateChanged += (_, _) => UpdateMaximizedMargin();
        StateChanged += (_, _) => UpdateShown();
        IsVisibleChanged += (_, _) => UpdateShown();
    }

    /// <summary>
    /// Кнопка «Свернуть» в заголовке окна.
    /// </summary>
    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        SystemCommands.MinimizeWindow(this);
    }

    /// <summary>
    /// Кнопка «Развернуть» в заголовке окна: разворачивает окно или возвращает его прежний размер.
    /// </summary>
    private void OnMaximizeClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
            SystemCommands.RestoreWindow(this);
        else
            SystemCommands.MaximizeWindow(this);
    }

    /// <summary>
    /// Кнопка «Закрыть» в заголовке окна: то же, что системная кнопка закрытия.
    /// </summary>
    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        SystemCommands.CloseWindow(this);
    }

    /// <summary>
    /// Пункт меню разделов выбран: меню закрывается, раздел открывается поверх колонок.
    /// </summary>
    private void OnMenuItemClick(object sender, RoutedEventArgs e)
    {
        MenuOpener.IsChecked = false;
    }

    /// <summary>
    /// Выключатель в строке устройства: включает или выключает подсветку этого устройства, не открывая его.
    /// </summary>
    private void OnDevicePowerClick(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: DeviceNavOption option } box)
            _viewModel.SetDeviceOn(option.Id, box.IsChecked == true);
    }

    /// <summary>
    /// Окно спрятано в трей или свёрнуто — живые цвета и превью не нужны.
    /// </summary>
    private void UpdateShown()
    {
        _viewModel.SetWindowShown(IsVisible && WindowState != WindowState.Minimized);
    }

    /// <summary>
    /// Развёрнутое окно со своей рамкой вылезает за край экрана на толщину рамки — отступ возвращает содержимое на экран.
    /// </summary>
    private void UpdateMaximizedMargin()
    {
        var frame = SystemParameters.WindowResizeBorderThickness;

        Root.Margin = WindowState == WindowState.Maximized
            ? new Thickness(frame.Left + 4, frame.Top + 4, frame.Right + 4, frame.Bottom + 4)
            : new Thickness(0);

        // Кнопка в заголовке: у развёрнутого окна — «Вернуть прежний размер»
        var maximized = WindowState == WindowState.Maximized;

        Controls.Appearance.SetIcon(MaximizeButton, maximized ? "" : "");
        MaximizeButton.ToolTip = maximized ? "Вернуть размер" : "Развернуть";
    }
}
