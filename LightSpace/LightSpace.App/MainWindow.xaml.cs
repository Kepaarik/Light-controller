using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LightSpace.App.Services;
using LightSpace.App.ViewModels;

namespace LightSpace.App;

/// <summary>
/// Главное окно приложения: три колонки — устройства, открытое устройство, пресеты и эффекты; разделы открываются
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
    /// Выключатель в строке устройства: включает или выключает подсветку этого устройства, не открывая его.
    /// </summary>
    private void OnDevicePowerClick(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: DeviceNavOption option } box)
            _viewModel.SetDeviceOn(option.Id, box.IsChecked == true);
    }

    /// <summary>
    /// Щелчок по строке устройства. В групповом контроле вся строка — отметка, поэтому открытое устройство не меняется.
    /// Щелчок по уже открытому устройству выбор не меняет, но из раздела возвращает к нему.
    /// </summary>
    private void OnDeviceRowPressed(object sender, MouseButtonEventArgs e)
    {
        for (var element = e.OriginalSource as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
        {
            // Выключатель и отметка в строке работают сами
            if (element is CheckBox)
                return;

            if (element is not ListBoxItem { DataContext: DeviceNavOption option })
                continue;

            if (_viewModel.Lighting.IsGroupMarkShown)
            {
                _viewModel.ToggleInGroup(option.Id);
                e.Handled = true;
            }
            else if (option.Id == _viewModel.SelectedDeviceId)
            {
                _viewModel.ShowOpenedDevice();
            }

            return;
        }
    }

    /// <summary>
    /// Отметка группы в строке устройства.
    /// </summary>
    private void OnGroupMarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: DeviceNavOption option } box)
            return;

        _viewModel.ToggleInGroup(option.Id);

        // Последнюю отметку снять нельзя: галочка возвращается на место
        box.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    /// <summary>
    /// Поле названия пресета открылось: курсор сразу в нём, название выделено.
    /// </summary>
    private void OnPresetNameVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
            return;

        var box = (TextBox)sender;

        box.Text = ((ProfileOption)box.DataContext).Name;

        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// Enter сохраняет название пресета, Esc оставляет прежнее.
    /// </summary>
    private void OnPresetNameKeyDown(object sender, KeyEventArgs e)
    {
        var box = (TextBox)sender;

        if (e.Key == Key.Enter)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        else if (e.Key != Key.Escape)
            return;

        ((ProfileOption)box.DataContext).IsRenaming = false;
        e.Handled = true;
    }

    /// <summary>
    /// Ушли из поля названия: название сохраняется.
    /// </summary>
    private void OnPresetNameLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var box = (TextBox)sender;

        if (box.DataContext is not ProfileOption { IsRenaming: true } preset)
            return;

        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        preset.IsRenaming = false;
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
