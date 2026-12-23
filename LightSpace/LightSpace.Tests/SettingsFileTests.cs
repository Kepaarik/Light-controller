using System.IO;
using LightSpace.App.Services;
using LightSpace.Core.Config;

namespace LightSpace.Tests;

/// <summary>
/// Перенос настроек файлом, новые разделы настроек и запись сочетаний клавиш.
/// </summary>
public sealed class SettingsFileTests
{
    [Fact]
    public void ExportedSettingsAreImportedBack()
    {
        var config = new AppConfig();
        config.Devices.Add(new DeviceConfig { Id = "a", CustomName = "Полка" });

        var preset = config.SaveProfile("Вечер");
        config.Programs.Add(new ProgramConfig { ProcessName = "vlc", ProfileId = preset.Id });
        config.Schedule.Add(new ScheduleEntryConfig { Time = "21:30", ProfileId = preset.Id });
        config.Hotkeys.NextPreset = "Ctrl+Alt+N";
        config.TurnOffWhenLocked = false;

        WithFile(path =>
        {
            ConfigStore.Export(config, path);

            var imported = ConfigStore.Import(path);

            Assert.Equal("Полка", Assert.Single(imported.Devices).CustomName);
            Assert.Equal("vlc", Assert.Single(imported.Programs).Title);
            Assert.Equal("21:30", Assert.Single(imported.Schedule).Time);
            Assert.Equal(preset.Id, imported.Schedule[0].ProfileId);
            Assert.Equal("Ctrl+Alt+N", imported.Hotkeys.NextPreset);
            Assert.False(imported.TurnOffWhenLocked);
        });
    }

    [Theory]
    [InlineData("не настройки")]
    [InlineData("[]")]
    [InlineData("""{ "name": "package", "version": "1.0" }""")]
    [InlineData("""{ "Version": "x", "Devices": [] }""")]
    [InlineData("""{ "Devices": [ { "Id": { } } ] }""")]
    public void ForeignFileIsRejected(string text)
    {
        WithFile(path =>
        {
            File.WriteAllText(path, text);

            Assert.Throws<FormatException>(() => ConfigStore.Import(path));
        });
    }

    [Fact]
    public void BrokenSectionsAreCleanedUp()
    {
        var config = ConfigStore.Parse("""
            {
              "Version": 6,
              "Programs": [ null, { "ProcessName": "" }, { "ProcessName": "vlc", "Title": null, "ProfileId": "нет такого" } ],
              "Schedule": [ null, { "Time": "24:10" }, { "Time": "8:05", "ProfileId": "нет такого" }, { "Time": "8:05" } ],
              "Hotkeys": { "NextPreset": null }
            }
            """);

        var program = Assert.Single(config.Programs);

        Assert.Equal("vlc", program.Title);
        Assert.Null(program.ProfileId);
        Assert.Equal("8:05", Assert.Single(config.Schedule).Time);
        Assert.Equal("", config.Hotkeys.NextPreset);
        Assert.False(config.Hotkeys.IsEnabled);
        Assert.True(config.TurnOffWhenLocked);
    }

    [Theory]
    [InlineData("Ctrl+Alt+Home")]
    [InlineData("Ctrl+Alt+Insert")]
    [InlineData("Ctrl+Alt+PageUp")]
    [InlineData("Ctrl+Alt+PageDown")]
    [InlineData("Ctrl+Shift+5")]
    [InlineData("Win+F9")]
    public void HotkeyTextIsReadBackTheSame(string text)
    {
        Assert.True(Hotkey.TryParse(text, out var hotkey));
        Assert.Equal(text, hotkey.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+LeftCtrl")]
    [InlineData("Ctrl+42")]
    [InlineData("Кнопка+A")]
    public void HotkeyWithoutModifierOrKeyIsRejected(string? text)
    {
        Assert.False(Hotkey.TryParse(text, out _));
    }

    private static void WithFile(Action<string> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lightspace-{Guid.NewGuid():N}.json");

        try
        {
            test(path);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
