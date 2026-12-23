using LightSpace.App.ViewModels;
using LightSpace.Core.Config;
using LightSpace.Engine;

namespace LightSpace.Tests;

/// <summary>
/// Модель окна: название и состояние устройства, пресеты и их отметка, вкладка «Экран», строка связи в меню трея.
/// </summary>
public sealed class MainViewModelTests
{
    [Fact]
    public void RenamedDeviceShowsNewNameEverywhere()
    {
        WithViewModel(vm =>
        {
            vm.RenameDevice("a", "  Стол  ");

            Assert.Equal("Стол", Settings(vm, "a").CustomName);
            Assert.Equal("Стол", vm.Devices.Items.Single(i => i.Device.Id == "a").Name);
            Assert.Equal("Стол", vm.DeviceNav.Single(d => d.Id == "a").Title);
        });
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ELK-BLE")]
    public void BlankNameOrDriverNameReturnsDriverName(string name)
    {
        WithViewModel(vm =>
        {
            vm.RenameDevice("a", "Стол");
            vm.RenameDevice("a", name);

            Assert.Null(Settings(vm, "a").CustomName);
            Assert.Equal("ELK-BLE", vm.Devices.Items.Single(i => i.Device.Id == "a").Name);
        });
    }

    [Fact]
    public void RenamingUnknownDeviceDoesNothing()
    {
        WithViewModel(vm =>
        {
            vm.RenameDevice("нет-такого", "Стол");

            Assert.All(vm.Devices.Items, i => Assert.Null(i.Device.Settings.CustomName));
        });
    }

    [Fact]
    public void DeviceShowsConnectionStatus()
    {
        WithViewModel(vm =>
        {
            var device = vm.Lighting.Devices.Single(d => d.Id == "a");

            Assert.Equal(DeviceStatus.NotFound, device.Status);
            Assert.Equal("Не найдено", device.StatusTitle);

            vm.Devices.Items.Single(i => i.Device.Id == "a").Device.Connect(new FakeLed("a", "ELK-BLE"), isLightingEnabled: false);
            device.RefreshStatus();

            Assert.Equal(DeviceStatus.Connected, device.Status);
            Assert.Equal("Подключено", device.StatusTitle);
        });
    }

    [Fact]
    public void TrayHeaderCountsDevicesOnline()
    {
        WithViewModel(vm =>
        {
            Assert.Equal("На связи 0 из 2", vm.Devices.ConnectionText);
            Assert.Equal("Нет связи: 2", vm.Devices.ProblemText);

            vm.Devices.Items.Single(i => i.Device.Id == "a").Device.Connect(new FakeLed("a", "ELK-BLE"), isLightingEnabled: false);

            Assert.Equal("На связи 1 из 2", vm.Devices.ConnectionText);
            Assert.Equal("Нет связи: 1", vm.Devices.ProblemText);

            vm.Devices.Items.Single(i => i.Device.Id == "b").Device.Connect(new FakeLed("b"), isLightingEnabled: false);

            Assert.Equal("На связи 2 из 2", vm.Devices.ConnectionText);
            Assert.Equal("", vm.Devices.ProblemText);
        });
    }

    [Fact]
    public void TrayHeaderWithoutDevicesSaysNoneFound()
    {
        WithViewModel(vm =>
        {
            Assert.Equal("Устройства не найдены", vm.Devices.ConnectionText);
            Assert.Equal("", vm.Devices.ProblemText);
        }, Config());
    }

    [Fact]
    public void ScreenTabFollowsStripBindingOnMonitorsPage()
    {
        var config = Config(("a", "Лента"));

        WithViewModel(vm =>
        {
            vm.Devices.Items.Single().Device.Connect(new FakeStrip("a"), isLightingEnabled: false);
            vm.Lighting.Reload();

            var changed = new List<string?>();
            vm.Lighting.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            // Ленту повесили за монитор и вернулись на главный экран: у неё появился «Экран»
            vm.OpenPageCommand.Execute(AppPage.Monitors);
            vm.Monitors.SelectedStripId = "a";
            vm.Monitors.BindCommand.Execute(null);
            vm.CloseOverlayCommand.Execute(null);

            Assert.Contains(nameof(DeviceLightingViewModel.ContentKinds), changed);
            Assert.Contains(ContentKindOption.Screen, vm.Lighting.ContentKinds);

            vm.Lighting.SelectedContentKind = ContentKindOption.Screen;
            vm.Lighting.PlayViewedKindCommand.Execute(null);

            Assert.Equal(ContentKind.Screen, config.EnsureDeviceLighting("a").Content.Kind);

            // Ленту сняли с монитора: «Экран» пропал, играет обычный эффект
            vm.OpenPageCommand.Execute(AppPage.Monitors);
            vm.Monitors.Selected!.UnbindCommand.Execute(null);
            vm.CloseOverlayCommand.Execute(null);

            Assert.Equal(ContentKind.Effect, config.EnsureDeviceLighting("a").Content.Kind);
            Assert.DoesNotContain(ContentKindOption.Screen, vm.Lighting.ContentKinds);
        }, config);
    }

    [Fact]
    public void NewProfileIsMarkedPlaying()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);

            var first = Assert.Single(vm.Profiles);

            Assert.True(vm.HasProfiles);
            Assert.True(first.IsActive);
            Assert.Equal(2, first.Devices.Count);

            vm.NewProfileCommand.Execute(null);

            Assert.False(first.IsActive);
            Assert.True(vm.Profiles[1].IsActive);
            Assert.Equal("Пресет 2", vm.Profiles[1].Name);
        });
    }

    [Fact]
    public void NewProfileDoesNotRepeatNameLeftAfterDeletion()
    {
        var config = Config(("a", "ELK-BLE"));

        // «Пресет 1» удалили, остался второй
        config.SaveProfile("Пресет 2");

        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);

            Assert.Equal(new[] { "Пресет 2", "Пресет 3" }, vm.Profiles.Select(p => p.Name));
        }, config);
    }

    [Fact]
    public void AppliedProfileIsMarkedPlaying()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.NewProfileCommand.Execute(null);

            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);

            Assert.True(vm.Profiles[0].IsActive);
            Assert.False(vm.Profiles[1].IsActive);
        });
    }

    [Fact]
    public void AppliedProfileRestoresDeviceBrightness()
    {
        var config = Config(("a", "ELK-BLE"), ("b", "Лента b"));

        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.Profiles[0].Devices.Single(d => d.Lighting.DeviceId == "a").Lighting.Brightness = 25;

            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);

            Assert.Equal(25, config.EnsureDeviceLighting("a").Brightness);
        }, config);
    }

    [Fact]
    public void RenamedProfileStaysMarkedPlaying()
    {
        WithViewModel(vm =>
        {
            vm.NewProfileCommand.Execute(null);

            var profile = vm.Profiles[0];

            profile.Name = "Ночь";

            // Название подсветку не меняет: играет тот же пресет, и сохранять в него нечего
            Assert.True(profile.IsActive);
            Assert.False(vm.IsPresetChanged);
        });
    }

    [Fact]
    public void OneColorStripOnMonitorPlaysScreen()
    {
        var config = Config(("a", "Лента"));

        WithViewModel(vm =>
        {
            vm.Devices.Items.Single().Device.Connect(new FakeLed("a"), isLightingEnabled: false);
            vm.Lighting.Reload();

            Assert.DoesNotContain(ContentKindOption.Screen, vm.Lighting.ContentKinds);

            vm.OpenPageCommand.Execute(AppPage.Monitors);
            vm.Monitors.SelectedStripId = "a";
            vm.Monitors.BindCommand.Execute(null);
            vm.CloseOverlayCommand.Execute(null);

            Assert.Contains(ContentKindOption.Screen, vm.Lighting.ContentKinds);
        }, config);
    }

    [Fact]
    public void SavedProfilesAreListedWithTheirDevices()
    {
        var config = Config(("a", "ELK-BLE"));
        var profile = config.SaveProfile("Ночь");

        WithViewModel(vm =>
        {
            var option = Assert.Single(vm.Profiles);

            Assert.Same(profile, option.Settings);
            Assert.False(option.IsActive);
            Assert.Equal("ELK-BLE", Assert.Single(option.Devices).Name);
        }, config);
    }

    private static DeviceConfig Settings(MainViewModel vm, string id)
    {
        return vm.Devices.Items.Single(i => i.Device.Id == id).Device.Settings;
    }

    /// <summary>
    /// Две ленты по умолчанию: «a» с именем от драйвера ELK-BLE и «b».
    /// </summary>
    private static void WithViewModel(Action<MainViewModel> test, AppConfig? config = null)
    {
        config ??= Config(("a", "ELK-BLE"), ("b", "Лента b"));

        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(config);

            try
            {
                test(vm);
            }
            finally
            {
                vm.Shutdown();
            }
        });
    }

    private static AppConfig Config(params (string Id, string Name)[] devices)
    {
        var config = new AppConfig();

        foreach (var (id, name) in devices)
            config.Devices.Add(new DeviceConfig { Id = id, Name = name });

        config.Normalize();

        return config;
    }
}
