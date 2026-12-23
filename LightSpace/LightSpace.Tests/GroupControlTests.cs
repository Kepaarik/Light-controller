using LightSpace.App.ViewModels;
using LightSpace.Core.Config;

namespace LightSpace.Tests;

/// <summary>
/// Групповой контроль: отметка сама ничего не меняет, а правки открытого устройства играют на всех отмеченных.
/// </summary>
public sealed class GroupControlTests
{
    [Fact]
    public void GroupStartsWithOpenedDeviceOnly()
    {
        WithViewModel((vm, _) =>
        {
            vm.StartGroupCommand.Execute(null);

            Assert.Equal(new[] { "a" }, Marked(vm));
            Assert.False(vm.Lighting.IsGroup);

            vm.ToggleInGroup("b");

            Assert.True(vm.Lighting.IsGroup);
            Assert.Equal("a", vm.SelectedDeviceId);
            Assert.Equal("2 устройства", vm.Lighting.Title);

            // Каждая группа собирается заново
            vm.FinishGroupCommand.Execute(null);
            vm.StartGroupCommand.Execute(null);

            Assert.Equal(new[] { "a" }, Marked(vm));
        });
    }

    [Fact]
    public void MarkingChangesNothingOnDevice()
    {
        WithViewModel((vm, config) =>
        {
            Light(config, "a", "fire", 100);
            Light(config, "b", "ocean", 30);

            StartGroup(vm, "b");

            Assert.Equal("ocean", config.EnsureDeviceLighting("b").Content.EffectId);
            Assert.Equal(30, config.EnsureDeviceLighting("b").Brightness);
        });
    }

    [Fact]
    public void OnlyEditedSettingGoesToGroup()
    {
        WithViewModel((vm, config) =>
        {
            Light(config, "a", "fire", 100);
            Light(config, "b", "ocean", 30);
            Light(config, "c", "ocean", 30);

            StartGroup(vm, "b");

            vm.Lighting.Brightness = 40;

            Assert.Equal(40, config.EnsureDeviceLighting("b").Brightness);
            Assert.Equal("ocean", config.EnsureDeviceLighting("b").Content.EffectId);

            var tile = vm.Lighting.Editor.Tiles.Last();

            config.EnsureDeviceLighting("b").Brightness = 55;
            vm.Lighting.Editor.SelectedTile = tile;

            Assert.Equal(config.EnsureDeviceLighting("a").Content.EffectId, config.EnsureDeviceLighting("b").Content.EffectId);
            Assert.Equal(55, config.EnsureDeviceLighting("b").Brightness);

            // Неотмеченное устройство не тронуто
            Assert.Equal("ocean", config.EnsureDeviceLighting("c").Content.EffectId);
            Assert.Equal(30, config.EnsureDeviceLighting("c").Brightness);
        });
    }

    [Fact]
    public void MatchGroupCopiesOpenedDeviceLighting()
    {
        WithViewModel((vm, config) =>
        {
            Light(config, "a", "fire", 80);
            Light(config, "b", "ocean", 30);

            StartGroup(vm, "b");
            vm.Lighting.MatchGroupCommand.Execute(null);

            Assert.Equal("fire", config.EnsureDeviceLighting("b").Content.EffectId);
            Assert.Equal(80, config.EnsureDeviceLighting("b").Brightness);

            // Группа распущена: устройства снова независимы
            vm.FinishGroupCommand.Execute(null);
            vm.Lighting.Brightness = 10;

            Assert.Equal(80, config.EnsureDeviceLighting("b").Brightness);
        });
    }

    [Fact]
    public void UnmarkingOpenedDeviceOpensNextAndLastMarkStays()
    {
        WithViewModel((vm, _) =>
        {
            StartGroup(vm, "b");

            vm.ToggleInGroup("a");

            Assert.Equal("b", vm.SelectedDeviceId);
            Assert.Equal(new[] { "b" }, Marked(vm));

            vm.ToggleInGroup("b");

            Assert.Equal(new[] { "b" }, Marked(vm));
        });
    }

    [Fact]
    public void DisconnectedDeviceIsNotMarked()
    {
        WithViewModel((vm, _) =>
        {
            StartGroup(vm, "offline");
            vm.Lighting.AreAllMarked = true;

            Assert.Equal(new[] { "a", "b", "c" }, Marked(vm));
            Assert.True(vm.Lighting.AreAllMarked);
        });
    }

    [Fact]
    public void GroupOffersOnlySharedContent()
    {
        WithViewModel((vm, config) =>
        {
            config.EnsureDeviceLighting("a").Content.Kind = ContentKind.Builtin;
            vm.Lighting.Reload();

            StartGroup(vm, "b");

            Assert.Equal(new[] { ContentKindOption.Effect, ContentKindOption.Music }, vm.Lighting.ContentKinds);
            Assert.Equal(ContentKindOption.Effect, vm.Lighting.SelectedContentKind);
            Assert.False(vm.Lighting.CanMatchGroup);

            vm.Lighting.PlayViewedKindCommand.Execute(null);

            Assert.Equal(ContentKind.Effect, config.EnsureDeviceLighting("a").Content.Kind);
            Assert.True(vm.Lighting.CanMatchGroup);
        });
    }

    [Fact]
    public void GroupSurvivesDeviceRefreshAndEndsInOtherSections()
    {
        WithViewModel((vm, _) =>
        {
            StartGroup(vm, "b");

            // Выключение устройства пересобирает список
            vm.SetDeviceOn("b", false);

            Assert.True(vm.Lighting.IsGroup);
            Assert.Equal(new[] { "a", "b" }, vm.Lighting.EditedDeviceIds);

            vm.OpenPageCommand.Execute(AppPage.Settings);

            Assert.False(vm.Lighting.IsGroupControl);
            Assert.Empty(Marked(vm));
        });
    }

    [Fact]
    public void PresetGroupIsItsMarkedDevices()
    {
        WithViewModel((vm, config) =>
        {
            vm.NewProfileCommand.Execute(null);
            vm.StartGroupCommand.Execute(null);
            vm.EditPresetCommand.Execute(vm.Profiles[0]);

            // Настройка пресета начинается без группы, даже если её до этого собирали
            Assert.False(vm.Lighting.IsGroupControl);

            foreach (var device in vm.Lighting.Devices)
                device.IsInPreset = device.Id is "a" or "b";

            vm.Lighting.IsGroupControl = true;
            vm.Lighting.Brightness = 20;

            Assert.Equal(20, config.EnsureDeviceLighting("b").Brightness);
            Assert.NotEqual(20, config.EnsureDeviceLighting("c").Brightness);

            vm.SavePresetCommand.Execute(null);

            Assert.False(vm.Lighting.IsGroupControl);
        });
    }

    [Theory]
    [InlineData(1, "1 устройство")]
    [InlineData(3, "3 устройства")]
    [InlineData(5, "5 устройств")]
    [InlineData(12, "12 устройств")]
    [InlineData(21, "21 устройство")]
    public void DevicesAreCountedInWords(int count, string expected)
    {
        Assert.Equal(expected, DeviceWords.Count(count));
    }

    private static void StartGroup(MainViewModel vm, string otherId)
    {
        vm.StartGroupCommand.Execute(null);
        vm.ToggleInGroup(otherId);
    }

    private static IEnumerable<string> Marked(MainViewModel vm)
    {
        return vm.Lighting.Devices.Where(d => d.IsInGroup).Select(d => d.Id);
    }

    private static void Light(AppConfig config, string deviceId, string effectId, int brightness)
    {
        var lighting = config.EnsureDeviceLighting(deviceId);

        lighting.Content.EffectId = effectId;
        lighting.Brightness = brightness;
    }

    /// <summary>
    /// Модель окна с тремя устройствами на связи и одним отключённым; открыто «a».
    /// </summary>
    private static void WithViewModel(Action<MainViewModel, AppConfig> test)
    {
        UiThread.Invoke(() =>
        {
            var config = new AppConfig();

            foreach (var id in new[] { "a", "b", "c", "offline" })
                config.Devices.Add(new DeviceConfig { Id = id, Name = $"Лента {id}" });

            config.Normalize();

            var vm = new MainViewModel(config);

            try
            {
                foreach (var item in vm.Devices.Items.Where(i => i.Device.Id != "offline"))
                    item.Device.Connect(new FakeLed(item.Device.Id), isLightingEnabled: false);

                // Переключение устройства пересобирает список: строки показывают, кто на связи
                vm.SetDeviceOn("c", false);
                vm.SetDeviceOn("c", true);
                vm.SelectedDeviceId = "a";

                test(vm, config);
            }
            finally
            {
                vm.Shutdown();
            }
        });
    }
}
