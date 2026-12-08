using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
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
            var vm = new MainViewModel(ConfigWithProfile());
            var connected = vm.Devices.Items.Single(i => i.Device.Id == "a");

            connected.Device.Connect(new FakeLed("a", "ELK-BLE"), isLightingEnabled: false);

            var window = new MainWindow(vm);

            try
            {
                UiThread.ShowOffscreen(window);

                foreach (var page in new[] { AppPage.Monitors, AppPage.Profiles, AppPage.Settings })
                {
                    vm.SelectedPage = page;
                    vm.Devices.SelectedItem = connected;
                    vm.SelectedProfile = vm.Profiles[0];

                    ShowEverything(window);
                }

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
    public void GroupShowsItsDevicesAndEffects()
    {
        var errors = UiThread.InvokeCollectingBindingErrors(() =>
        {
            var vm = new MainViewModel(ConfigWithProfile());
            var window = new MainWindow(vm);

            try
            {
                vm.SelectedPage = AppPage.Profiles;
                vm.SelectedProfile = vm.Profiles[0];
                UiThread.ShowOffscreen(window);

                var page = UiThread.Descendants<ProfilesPage>(window).Single();
                var create = Assert.Single(UiThread.Descendants<Button>(page), b => b.Content as string == "Создать группу");

                Assert.True(create.IsVisible);
                Assert.DoesNotContain(UiThread.Descendants<GroupEffectsPanel>(page), p => p.IsVisible);

                create.Command.Execute(create.CommandParameter);
                window.UpdateLayout();

                var scene = vm.Profiles[0].Settings.Scene!;

                // Группа: эффект целиком на каждом устройстве, без расстановки на холсте
                Assert.Equal(SceneSpread.Synced, scene.Spread);
                Assert.True(scene.IsWholeScene);
                Assert.False(create.IsVisible);
                Assert.Empty(UiThread.Descendants<SceneCanvas>(page));

                // Справа — эффекты группы, как на главном экране
                var effects = Assert.Single(UiThread.Descendants<GroupEffectsPanel>(page), p => p.IsVisible);

                Assert.Same(vm.Profiles[0].Scene, effects.DataContext);
                Assert.Contains(UiThread.Descendants<Button>(page), b => b.ToolTip as string == "Удалить группу" && b.IsVisible);

                // Посередине — устройства группы галочками: снятая галочка убирает устройство из группы
                var boxes = UiThread.Descendants<CheckBox>(page).Where(c => c.DataContext is SceneMemberViewModel && c.IsVisible).ToList();

                Assert.Equal(scene.Devices.Count, boxes.Count);

                var member = (SceneMemberViewModel)boxes[0].DataContext;

                member.IsIncluded = false;

                Assert.DoesNotContain(scene.Devices, d => d.DeviceId == member.DeviceId);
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
                         "MotionFast", "MotionNormal", "MotionSlow", "RadiusTile", "RadiusFlyout", "GapTop12", "GapTop24",
                         "GapLeft16", "GapBottom12", "GapVertical4", "GapVertical8", "GapHorizontal12", "FieldLabelMargin",
                         "IconLabelGap", "PaddingBanner", "SliderIconMargin", "Disclosure"
                     })
                Assert.NotNull(resources[key]);

            // Слой окна скруглён сильнее карточек на нём, быстрое движение короче обычного, обычное — короче медленного
            Assert.True(((CornerRadius)resources["RadiusLayer"]).TopLeft > ((CornerRadius)resources["RadiusCard"]).TopLeft);
            Assert.True(((Duration)resources["MotionFast"]).TimeSpan < ((Duration)resources["MotionNormal"]).TimeSpan);
            Assert.True(((Duration)resources["MotionNormal"]).TimeSpan < ((Duration)resources["MotionSlow"]).TimeSpan);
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
