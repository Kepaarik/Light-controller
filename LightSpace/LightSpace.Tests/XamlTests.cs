using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LightSpace.App;
using LightSpace.App.Controls;
using LightSpace.App.ViewModels;
using LightSpace.App.Views;
using LightSpace.Core.Config;

namespace LightSpace.Tests;

/// <summary>
/// Разметка окна и меню трея загружается: все ресурсы находятся, шаблоны применяются, привязки ведут к существующим свойствам.
/// Ошибку в ресурсе сборка не ловит — она видна только при загрузке страницы.
/// </summary>
public sealed class XamlTests
{
    [Fact]
    public void EveryPageOfMainWindowLoads()
    {
        var errors = UiThread.InvokeCollectingBindingErrors(() =>
        {
            var config = ConfigWithProfile();

            config.Programs.Add(new ProgramConfig { ProcessName = "vlc", Title = "VLC", ProfileId = config.Profiles[0].Id });
            config.Schedule.Add(new ScheduleEntryConfig { ProfileId = config.Profiles[0].Id });
            config.Schedule.Add(new ScheduleEntryConfig { Time = "23:30" });

            var vm = new MainViewModel(config);
            var connected = vm.Devices.Items.Single(i => i.Device.Id == "a");

            connected.Device.Connect(new FakeLed("a", "ELK-BLE"), isLightingEnabled: false);

            var window = new MainWindow(vm);

            try
            {
                UiThread.ShowOffscreen(window);

                foreach (var page in new[] { AppPage.Monitors, AppPage.Games, AppPage.Settings })
                {
                    vm.SelectedPage = page;
                    ShowEverything(window);
                }

                // Вкладка журнала в настройках и программа, открытая в играх вместо Dota 2
                UiThread.Descendants<ListBox>(window).Single(l => l.Name == "Tabs").SelectedIndex = 1;
                ShowEverything(window);

                vm.SelectedPage = AppPage.Games;
                vm.Games.Selected = vm.Games.Items[1];
                ShowEverything(window);

                // Пресет играет с изменениями: видны «Сохранить» и «Вернуть»
                vm.ApplyProfileCommand.Execute(vm.Profiles[0]);
                vm.Lighting.Brightness = 15;
                Assert.True(vm.IsPresetChangeShown);

                // Страница подключённого устройства и устройства, которого сейчас нет; раздел поверх колонок закрыт
                vm.CloseOverlayCommand.Execute(null);

                foreach (var id in new[] { "a", "b" })
                {
                    vm.SelectedDeviceId = id;

                    Assert.Equal(AppPage.Device, vm.SelectedPage);
                    ShowEverything(window);
                }
            }
            finally
            {
                window.Close();
                vm.Shutdown();
            }
        });

        Assert.Empty(errors);
    }

    [Fact]
    public void BrokenBindingIsCaught()
    {
        // Проверка самой проверки: привязка к несуществующему свойству должна попасть в ошибки
        var errors = UiThread.InvokeCollectingBindingErrors(() =>
        {
            var text = new TextBlock { DataContext = new object() };
            var window = new Window { Content = text, Width = 200, Height = 200 };

            text.SetBinding(TextBlock.TextProperty, "НетТакогоСвойства");

            try
            {
                UiThread.ShowOffscreen(window);
            }
            finally
            {
                window.Close();
            }
        });

        Assert.Contains(errors, e => e.Contains("НетТакогоСвойства", StringComparison.Ordinal));
    }

    [Fact]
    public void PickedProgramIsAddedAndPickerIsEmptyAgain()
    {
        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(ConfigWithProfile());
            var window = new MainWindow(vm);

            try
            {
                vm.SelectedPage = AppPage.Games;
                UiThread.ShowOffscreen(window);

                var page = UiThread.Descendants<GamesPage>(window).Single();
                var picker = UiThread.Descendants<SearchPicker>(page).Single(p => p.OpenCommand != null);

                picker.SetCurrentValue(SearchPicker.SelectedItemProperty, new RunningProgram("нет такой", "Проигрыватель"));

                Assert.Equal("Проигрыватель", vm.Games.OpenedProgram?.Title);
                Assert.Null(picker.SelectedItem);

                // Та же программа второй раз не добавляется
                vm.Games.Selected = vm.Dota;
                picker.SetCurrentValue(SearchPicker.SelectedItemProperty, new RunningProgram("НЕТ ТАКОЙ", "Проигрыватель"));

                Assert.Equal(2, vm.Games.Items.Count);
                Assert.NotNull(vm.Games.OpenedProgram);
            }
            finally
            {
                window.Close();
                vm.Shutdown();
            }
        });
    }

    [Fact]
    public void SettingsHideUpdateBannerWithoutUpdate()
    {
        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(ConfigWithProfile());
            var window = new MainWindow(vm);

            try
            {
                vm.SelectedPage = AppPage.Settings;
                UiThread.ShowOffscreen(window);

                var page = UiThread.Descendants<SettingsPage>(window).Single();

                // Без найденного обновления плашки «Скачать» не видно
                Assert.DoesNotContain(UiThread.Descendants<Button>(page), b => b.Content as string == "Скачать" && b.IsVisible);
            }
            finally
            {
                window.Close();
                vm.Shutdown();
            }
        });
    }

    [Fact]
    public void TrayMenuShowsDevicesOnline()
    {
        var errors = UiThread.InvokeCollectingBindingErrors(() =>
        {
            var vm = new MainViewModel(ConfigWithProfile());

            vm.Devices.Items.Single(i => i.Device.Id == "a").Device.Connect(new FakeLed("a", "ELK-BLE"), isLightingEnabled: false);
            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);

            var menu = new TrayMenuWindow(vm, () => { }, () => { });

            try
            {
                UiThread.ShowOffscreen(menu);

                var texts = UiThread.Descendants<TextBlock>(menu).Select(t => t.Text).ToList();

                Assert.Contains("Light Space", texts);
                Assert.Contains("На связи 1 из 2", texts);
                Assert.Contains("Нет связи: 1", texts);
                Assert.Contains(UiThread.Descendants<ValueSlider>(menu), s => s.Label == "Общая яркость");

                // Значок солнца у ползунка яркости
                Assert.Contains("", texts);
            }
            finally
            {
                menu.Close();
                vm.Shutdown();
            }
        });

        Assert.Empty(errors);
    }

    [Fact]
    public void NewTokensAreDefined()
    {
        UiThread.Invoke(() =>
        {
            var resources = Application.Current.Resources;

            foreach (var key in new[]
                     {
                         "MotionFast", "MotionNormal", "RadiusTile", "RadiusFlyout", "GapTop12", "GapTop24",
                         "GapLeft16", "GapBottom12", "GapVertical8", "GapHorizontal12", "PaddingBanner", "SliderIconMargin",
                         "Disclosure"
                     })
                Assert.NotNull(resources[key]);

            // Быстрое движение короче обычного
            Assert.True(((Duration)resources["MotionFast"]).TimeSpan < ((Duration)resources["MotionNormal"]).TimeSpan);
        });
    }

    /// <summary>
    /// Применяет шаблоны страницы и раскрывает все свёрнутые разделы, чтобы загрузилась и их разметка.
    /// </summary>
    private static void ShowEverything(Window window)
    {
        window.UpdateLayout();

        // Раскрытый раздел может открыть вложенные — проходим, пока закрытых не останется
        for (var pass = 0; pass < 3; pass++)
        {
            var folded = UiThread.Descendants<Expander>(window).Where(e => !e.IsExpanded).ToList();

            if (folded.Count == 0)
                break;

            foreach (var expander in folded)
                expander.IsExpanded = true;

            window.UpdateLayout();
        }
    }

    [Fact]
    public void NetworkKeyIsEnteredOnTuyaDevicePage()
    {
        UiThread.Invoke(() =>
        {
            var config = ConfigWithProfile();
            config.Devices.Add(new DeviceConfig { Id = "tuya:abcd1234", Name = "Tuya" });

            var vm = new MainViewModel(config);
            var window = new MainWindow(vm);

            try
            {
                UiThread.ShowOffscreen(window);

                vm.SelectedDeviceId = "a";
                window.UpdateLayout();

                Assert.False(KeyBox(window).IsVisible);

                vm.SelectedDeviceId = "tuya:abcd1234";
                window.UpdateLayout();

                Assert.True(KeyBox(window).IsVisible);

                KeyBox(window).Text = "0123456789abcdef";
                vm.OpenedDevice!.SaveNetworkKeyCommand.Execute(null);

                Assert.Equal("0123456789abcdef", config.Devices.Single(d => d.Id == "tuya:abcd1234").LocalKey);
            }
            finally
            {
                window.Close();
                vm.Shutdown();
            }
        });
    }

    [Fact]
    public void OpenedStripStaysOpenOnMonitorsPage()
    {
        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(ConfigWithProfile());
            var window = new MainWindow(vm);

            try
            {
                UiThread.ShowOffscreen(window);

                // Справа — устройство, открытое в общем списке слева; щелчок по другому страницу не закрывает
                vm.OpenPageCommand.Execute(AppPage.Monitors);
                window.UpdateLayout();

                Assert.Equal("a", vm.Monitors.SelectedStripId);

                vm.SelectedDeviceId = "b";
                vm.Monitors.BindCommand.Execute(null);
                window.UpdateLayout();

                Assert.Equal(AppPage.Monitors, vm.SelectedPage);

                Assert.Equal("b", vm.Monitors.SelectedStripId);
                Assert.True(vm.Monitors.IsStripBoundHere);
            }
            finally
            {
                window.Close();
                vm.Shutdown();
            }
        });
    }

    private static TextBox KeyBox(Window window)
    {
        return UiThread.Descendants<TextBox>(window).Single(t => AutomationProperties.GetName(t) == "Local Key");
    }

    private static AppConfig ConfigWithProfile()
    {
        var config = new AppConfig();

        config.Devices.Add(new DeviceConfig { Id = "a", Name = "ELK-BLE" });
        config.Devices.Add(new DeviceConfig { Id = "b", Name = "Лента b" });
        config.Normalize();
        config.SaveProfile("Вечер");

        return config;
    }
}
