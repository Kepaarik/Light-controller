using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using LightSpace.App;
using LightSpace.App.ViewModels;
using LightSpace.App.Views;
using LightSpace.Core.Config;
using LightSpace.Engine;

namespace LightSpace.Tests;

/// <summary>
/// Выключатель отдельного устройства: гасит только его, переживает общий выключатель и перезапуск, не трогает профиль.
/// </summary>
public sealed class DevicePowerTests
{
    [Fact]
    public void DeviceIsOnByDefaultAndWhenSettingIsMissing()
    {
        var config = ConfigStore.Parse("""
            {
              "Version": 4,
              "Devices": [ { "Id": "a" }, { "Id": "b", "IsOn": false } ]
            }
            """);

        Assert.True(new DeviceConfig().IsOn);
        Assert.True(config.Devices.Single(d => d.Id == "a").IsOn);
        Assert.False(config.Devices.Single(d => d.Id == "b").IsOn);
    }

    [Fact]
    public void SwitchedOffDeviceGoesDarkAndOthersKeepPlaying()
    {
        using var manager = Manager(out var a, out var b);

        manager.SetDeviceOn(a, false);

        Assert.False(a.Settings.IsOn);
        Assert.False(a.Output!.IsEnabled);
        Assert.True(b.Output!.IsEnabled);

        manager.SetDeviceOn(a, true);

        Assert.True(a.Settings.IsOn);
        Assert.True(a.Output.IsEnabled);
    }

    [Fact]
    public void SwitchingReportsChangeOnlyWhenStateChanges()
    {
        using var manager = Manager(out var a, out _);
        var changes = 0;

        manager.DevicesChanged += (_, _) => changes++;

        manager.SetDeviceOn(a, true);
        manager.SetDeviceOn(a, false);
        manager.SetDeviceOn(a, false);

        Assert.Equal(1, changes);
    }

    [Fact]
    public void SwitchedOffDeviceStaysDarkWhenAllLightingComesBack()
    {
        using var manager = Manager(out var a, out var b);

        manager.SetDeviceOn(a, false);
        manager.SetLightingEnabled(false);

        Assert.False(b.Output!.IsEnabled);

        manager.SetLightingEnabled(true);

        Assert.False(a.Output!.IsEnabled);
        Assert.True(b.Output.IsEnabled);
    }

    [Fact]
    public void DeviceSwitchedOnWhileAllLightingIsOffStaysDark()
    {
        using var manager = Manager(out var a, out _);

        manager.SetDeviceOn(a, false);
        manager.SetLightingEnabled(false);
        manager.SetDeviceOn(a, true);

        Assert.True(a.Settings.IsOn);
        Assert.False(a.Output!.IsEnabled);

        manager.SetLightingEnabled(true);

        Assert.True(a.Output.IsEnabled);
    }

    [Fact]
    public void DeviceThatFailsToCloseStillDisconnects()
    {
        using var manager = Manager(out var a, out var b);

        a.Connect(new UnpluggedLed("a"), isLightingEnabled: true);
        a.Disconnect();

        Assert.Null(a.Output);
        Assert.NotNull(b.Output);
    }

    /// <summary>
    /// Устройство, которое выдернули из USB: его соединение закрывается с ошибкой.
    /// </summary>
    private sealed class UnpluggedLed : FakeLed
    {
        public UnpluggedLed(string id) : base(id)
        {
        }

        public override void Dispose()
        {
            throw new IOException("Порт пропал");
        }
    }

    [Fact]
    public void SwitchedOffDeviceIsShownOffInMenuAndList()
    {
        WithViewModel(vm =>
        {
            vm.SetDeviceOn("a", false);

            Assert.False(vm.DeviceNav.Single(d => d.Id == "a").Device.IsOn);
            Assert.True(vm.DeviceNav.Single(d => d.Id == "b").Device.IsOn);
            Assert.False(vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn);
        });
    }

    [Fact]
    public void SwitchInDeviceListTurnsDeviceOff()
    {
        WithViewModel(vm =>
        {
            var item = vm.Devices.Items.Single(i => i.Device.Id == "a");

            item.IsOn = false;

            Assert.False(item.Device.Settings.IsOn);
            Assert.False(item.Device.Output!.IsEnabled);
            Assert.False(vm.DeviceNav.Single(d => d.Id == "a").Device.IsOn);
        });
    }

    [Fact]
    public void SwitchingDeviceKeepsProfileMarkedPlaying()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.SetDeviceOn("a", false);

            Assert.True(vm.Profiles[0].IsActive);

            vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn = true;

            Assert.True(vm.Profiles[0].IsActive);
        });
    }

    [Fact]
    public void ProfileDoesNotSwitchDevicesOnOrOff()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.SetDeviceOn("a", false);

            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);

            Assert.False(vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn);
        });
    }

    [Fact]
    public void AllDevicesSwitchedOffCountsAsLightingOff()
    {
        WithViewModel(vm =>
        {
            vm.SetDeviceOn("a", false);

            Assert.False(vm.IsLightingOff);

            vm.SetDeviceOn("b", false);

            Assert.True(vm.IsLightingOff);
            Assert.True(vm.Settings.LightingEnabled);
        });
    }

    [Fact]
    public void TurningLightingOnSwitchesOnDevicesWhenAllWereOff()
    {
        WithViewModel(vm =>
        {
            vm.SetDeviceOn("a", false);
            vm.SetDeviceOn("b", false);

            vm.ToggleLightingCommand.Execute(null);

            Assert.False(vm.IsLightingOff);
            Assert.All(vm.Devices.Items, i => Assert.True(i.IsOn));
            Assert.All(vm.Devices.Items, i => Assert.True(i.Device.Output!.IsEnabled));
        });
    }

    [Fact]
    public void TurningLightingOnKeepsSingleSwitchedOffDeviceOff()
    {
        WithViewModel(vm =>
        {
            vm.SetDeviceOn("a", false);

            vm.ToggleLightingCommand.Execute(null);

            Assert.True(vm.IsLightingOff);

            vm.ToggleLightingCommand.Execute(null);

            Assert.False(vm.IsLightingOff);
            Assert.False(vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn);
            Assert.True(vm.Devices.Items.Single(i => i.Device.Id == "b").IsOn);
        });
    }

    [Fact]
    public void SwitchingUnknownDeviceDoesNothing()
    {
        WithViewModel(vm =>
        {
            vm.SetDeviceOn("нет-такого", false);

            Assert.All(vm.Devices.Items, i => Assert.True(i.IsOn));
        });
    }

    [Fact]
    public void SwitchInDeviceHeaderTurnsDeviceOffAndBack()
    {
        WithViewModel(vm =>
        {
            var window = new MainWindow(vm);

            try
            {
                vm.SelectedDeviceId = "a";
                UiThread.ShowOffscreen(window);

                var page = UiThread.Descendants<DevicePage>(window).Single();

                Assert.True(PowerSwitch(page).IsChecked);

                Toggle(PowerSwitch(page));
                window.UpdateLayout();

                Assert.False(vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn);
                Assert.True(vm.Devices.Items.Single(i => i.Device.Id == "b").IsOn);
                Assert.False(PowerSwitch(page).IsChecked);
                Assert.Equal(AppPage.Device, vm.SelectedPage);

                Toggle(PowerSwitch(page));

                Assert.True(vm.Devices.Items.Single(i => i.Device.Id == "a").IsOn);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static CheckBox PowerSwitch(DevicePage page)
    {
        return (CheckBox)page.FindName("PowerSwitch")!;
    }

    /// <summary>
    /// Щелчок по переключателю, как мышью: сначала он переключается, потом приходит событие щелчка.
    /// </summary>
    private static void Toggle(CheckBox checkBox)
    {
        checkBox.IsChecked = checkBox.IsChecked != true;
        checkBox.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>
    /// Менеджер с двумя подключёнными устройствами «a» и «b»; подсветка включена.
    /// </summary>
    private static DeviceManager Manager(out ManagedDevice a, out ManagedDevice b)
    {
        var config = Config();
        var manager = new DeviceManager(config);

        a = manager.Devices.Single(d => d.Id == "a");
        b = manager.Devices.Single(d => d.Id == "b");

        a.Connect(new FakeLed("a"), isLightingEnabled: true);
        b.Connect(new FakeLed("b"), isLightingEnabled: true);

        return manager;
    }

    [Fact]
    public void NewPresetIsNamedRightAway()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);

            var preset = vm.Profiles.Single();

            Assert.True(preset.IsRenaming);

            preset.Name = "Вечер";
            preset.IsRenaming = false;

            Assert.Equal("Вечер", preset.Settings.Name);

            preset.RenameCommand.Execute(null);

            Assert.True(preset.IsRenaming);
        });
    }

    [Fact]
    public void EditedPresetSavesCheckedDevicesWithTheirLighting()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);

            var preset = vm.Profiles.Single();

            vm.EditPresetCommand.Execute(preset);

            // По умолчанию отмечены устройства, которые были в пресете
            Assert.True(vm.IsEditingPreset);
            Assert.All(vm.Lighting.Devices, d => Assert.Equal(preset.Settings.DeviceLighting.Any(l => l.DeviceId == d.Id), d.IsInPreset));

            vm.Lighting.Devices.Single(d => d.Id == "b").IsInPreset = false;
            vm.SelectedDeviceId = "a";
            vm.Lighting.Brightness = 35;

            vm.SavePresetCommand.Execute(null);

            var lighting = Assert.Single(preset.Settings.DeviceLighting);

            Assert.Equal("a", lighting.DeviceId);
            Assert.Equal(35, lighting.Brightness);
            Assert.False(vm.IsEditingPreset);
            Assert.All(vm.Lighting.Devices, d => Assert.False(d.IsInPreset));
        });
    }

    [Fact]
    public void SwitchingPresetKeepsEditsInThePreviousOne()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.NewProfileCommand.Execute(null);

            var first = vm.Profiles[0];
            var second = vm.Profiles[1];

            vm.ApplyProfileCommand.Execute(first);
            vm.SelectedDeviceId = "a";
            vm.Lighting.Brightness = 35;

            vm.ApplyProfileCommand.Execute(second);

            Assert.Equal(35, first.Settings.DeviceLighting.Single(l => l.DeviceId == "a").Brightness);
            Assert.NotEqual(35, second.Settings.DeviceLighting.Single(l => l.DeviceId == "a").Brightness);
        });
    }

    [Fact]
    public void GroupControlPlaysOpenedDeviceSettingsOnCheckedDevices()
    {
        WithViewModel(vm =>
        {
            vm.SelectedDeviceId = "a";
            vm.Lighting.IsGroupControl = true;
            vm.Lighting.Devices.Single(d => d.Id == "b").IsInGroup = true;

            var tile = vm.Lighting.Editor.Tiles.Last();

            vm.Lighting.Brightness = 40;
            vm.Lighting.Editor.SelectedTile = tile;

            vm.SelectedDeviceId = "b";

            Assert.Equal(40, vm.Lighting.Brightness);
            Assert.Equal(tile.Title, vm.Lighting.Editor.SelectedTile?.Title);

            // Без группового контроля правка остаётся на открытом устройстве
            vm.Lighting.IsGroupControl = false;
            vm.Lighting.Brightness = 70;
            vm.SelectedDeviceId = "a";

            Assert.Equal(40, vm.Lighting.Brightness);
        });
    }

    /// <summary>
    /// Модель окна с двумя подключёнными устройствами «a» и «b».
    /// </summary>
    private static void WithViewModel(Action<MainViewModel> test)
    {
        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(Config());

            try
            {
                foreach (var id in new[] { "a", "b" })
                    vm.Devices.Items.Single(i => i.Device.Id == id).Device.Connect(new FakeLed(id), isLightingEnabled: true);

                test(vm);
            }
            finally
            {
                vm.Shutdown();
            }
        });
    }

    private static AppConfig Config()
    {
        var config = new AppConfig();

        config.Devices.Add(new DeviceConfig { Id = "a", Name = "Лента a" });
        config.Devices.Add(new DeviceConfig { Id = "b", Name = "Лента b" });
        config.Normalize();

        return config;
    }
}
