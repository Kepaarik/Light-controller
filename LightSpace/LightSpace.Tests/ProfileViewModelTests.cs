using System.Windows.Media;
using LightSpace.App.ViewModels;
using LightSpace.Core.Config;
using LightSpace.Engine;
using LightSpace.Engine.Effects;

namespace LightSpace.Tests;

/// <summary>
/// Пресет на главном экране и в меню трея: что он включает на каждом устройстве и правка названия.
/// </summary>
public sealed class ProfileViewModelTests
{
    [Fact]
    public void EffectIsDescribedByItsTitle()
    {
        var content = new ContentConfig { Kind = ContentKind.Effect, EffectId = "solid" };

        Assert.Equal($"Эффект · {EffectLibrary.Solid.Title}", ProfileDeviceViewModel.DescribeContent(content, "a", null));
    }

    [Fact]
    public void UnknownEffectIsDescribedAsSolidColor()
    {
        var content = new ContentConfig { Kind = ContentKind.Effect, EffectId = "нет-такого" };

        Assert.Equal($"Эффект · {EffectLibrary.Solid.Title}", ProfileDeviceViewModel.DescribeContent(content, "a", null));
    }

    [Theory]
    [InlineData(ContentKind.Music, "Музыка")]
    [InlineData(ContentKind.Screen, "Экран")]
    public void OtherKindsAreDescribedByName(ContentKind kind, string expected)
    {
        Assert.Equal(expected, ProfileDeviceViewModel.DescribeContent(new ContentConfig { Kind = kind }, "a", null));
    }

    [Fact]
    public void BuiltinEffectOfConnectedDeviceIsDescribedByItsTitle()
    {
        var device = ConnectedDevice(new FakeBuiltinLed("a"));
        var content = BuiltinContent("a", 7);

        Assert.Equal("Встроенный · Пульс", ProfileDeviceViewModel.DescribeContent(content, "a", device));

        device.Disconnect();
    }

    [Fact]
    public void BuiltinEffectWithoutConnectedDeviceHasGeneralDescription()
    {
        var content = BuiltinContent("a", 7);

        Assert.Equal("Встроенный эффект", ProfileDeviceViewModel.DescribeContent(content, "a", null));
        Assert.Equal("Встроенный эффект", ProfileDeviceViewModel.DescribeContent(content, "a", new ManagedDevice(new DeviceConfig { Id = "a" })));
    }

    [Fact]
    public void UnknownBuiltinEffectHasGeneralDescription()
    {
        var device = ConnectedDevice(new FakeBuiltinLed("a"));

        Assert.Equal("Встроенный эффект", ProfileDeviceViewModel.DescribeContent(BuiltinContent("a", 99), "a", device));

        device.Disconnect();
    }

    [Fact]
    public void ForgottenDeviceIsShownAsForgotten()
    {
        var row = new ProfileDeviceViewModel(DeviceLightingConfig.For("a", new ContentConfig(), 50), null);

        Assert.Equal("Забытое устройство", row.Name);
    }

    [Fact]
    public void KnownDeviceShowsItsCustomName()
    {
        var device = new ManagedDevice(new DeviceConfig { Id = "a", Name = "ELK-BLE", CustomName = "Стол" });
        var row = new ProfileDeviceViewModel(DeviceLightingConfig.For("a", new ContentConfig(), 50), device);

        Assert.Equal("Стол", row.Name);
    }

    [Fact]
    public void ProfileListsItsDevices()
    {
        var profile = Profile(("a", 30), ("b", 80));
        var option = new ProfileOption(profile, id => Device(id), () => { });

        Assert.Equal(2, option.Devices.Count);
        Assert.Equal(
            $"Лента a: Эффект · {EffectLibrary.Solid.Title}, 30 %{Environment.NewLine}Лента b: Эффект · {EffectLibrary.Solid.Title}, 80 %",
            option.SummaryText);
    }

    [Fact]
    public void PresetStripShowsColorsOfEveryDevice()
    {
        var profile = Profile(("a", 30), ("b", 80));

        profile.DeviceLighting[0].Content.Effects["solid"] = new EffectValuesConfig { Colors = { ["color"] = "#FF0000" } };
        profile.DeviceLighting[1].Content = new ContentConfig { Kind = ContentKind.Music, Music = { Colors = MusicColors.Single, Color = "#0000FF" } };

        var option = new ProfileOption(profile, id => Device(id), () => { });
        var stops = ((LinearGradientBrush)option.PresetBrush).GradientStops;

        Assert.Equal("2 устройства", option.DeviceCountText);

        // Первая половина полосы — первое устройство, вторая — второе
        Assert.All(stops.Where(s => s.Offset < 0.5), s => Assert.Equal(Colors.Red, s.Color));
        Assert.All(stops.Where(s => s.Offset > 0.5), s => Assert.Equal(Colors.Blue, s.Color));
        Assert.Equal(1, stops.Max(s => s.Offset));
    }

    [Fact]
    public void EmptyProfileSaysSo()
    {
        var option = new ProfileOption(Profile(), _ => null, () => { });

        Assert.Equal("В пресете нет устройств", option.SummaryText);
    }

    [Fact]
    public void NameIsTrimmed()
    {
        var changes = 0;
        var option = new ProfileOption(Profile(), _ => null, () => changes++);

        option.Name = "  Ночь  ";

        Assert.Equal("Ночь", option.Settings.Name);
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Вечер")]
    public void BlankOrSameNameIsNotSaved(string name)
    {
        var changes = 0;
        var option = new ProfileOption(Profile(), _ => null, () => changes++);
        var changed = new List<string?>();

        option.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        option.Name = name;

        Assert.Equal("Вечер", option.Settings.Name);
        Assert.Equal(0, changes);

        // Поле названия возвращается к сохранённому
        Assert.Contains(nameof(ProfileOption.Name), changed);
    }

    [Fact]
    public void ReloadShowsRewrittenProfile()
    {
        var profile = Profile(("a", 30));
        var option = new ProfileOption(profile, id => Device(id), () => { });

        profile.DeviceLighting = new List<DeviceLightingConfig> { DeviceLightingConfig.For("b", new ContentConfig { Kind = ContentKind.Music }, 70) };
        option.Reload();

        var row = Assert.Single(option.Devices);

        Assert.Equal("Лента b", row.Name);
        Assert.Equal("Музыка", row.ContentText);
    }

    private static ProfileConfig Profile(params (string Id, int Brightness)[] devices)
    {
        return new ProfileConfig
        {
            Id = ProfileConfig.NewId(),
            Name = "Вечер",
            DeviceLighting = devices.Select(d => DeviceLightingConfig.For(d.Id, new ContentConfig(), d.Brightness)).ToList()
        };
    }

    private static ManagedDevice Device(string id)
    {
        return new ManagedDevice(new DeviceConfig { Id = id, Name = $"Лента {id}" });
    }

    private static ManagedDevice ConnectedDevice(FakeLed driver)
    {
        var device = new ManagedDevice(new DeviceConfig { Id = driver.Id });

        device.Connect(driver, isLightingEnabled: false);

        return device;
    }

    private static ContentConfig BuiltinContent(string deviceId, int effectId)
    {
        var content = new ContentConfig { Kind = ContentKind.Builtin };

        content.Builtin.Effects[deviceId] = effectId;

        return content;
    }
}
