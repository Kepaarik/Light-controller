using System.Reflection;
using LightSpace.App.ViewModels;
using LightSpace.Core;
using LightSpace.Core.Config;

namespace LightSpace.Tests;

/// <summary>
/// Что меняет подсветку помимо прямых правок: пресеты с изменениями, отмена, игры, таймер, расписание и горячие клавиши.
/// </summary>
public sealed class AutomationTests
{
    private static readonly DateTime Evening = new(2026, 3, 10, 20, 0, 0);

    [Fact]
    public void ChangedPresetIsSavedOnlyOnRequest()
    {
        WithViewModel((vm, _) =>
        {
            var preset = vm.Profiles[0];

            vm.ApplyProfileCommand.Execute(preset);
            Assert.False(vm.IsPresetChangeShown);

            vm.Lighting.Brightness = 35;

            Assert.True(vm.IsPresetChangeShown);
            Assert.True(preset.IsActive);
            Assert.Equal(80, BrightnessIn(preset));

            vm.SavePresetChangesCommand.Execute(null);

            Assert.False(vm.IsPresetChanged);
            Assert.Equal(35, BrightnessIn(preset));
        });
    }

    [Fact]
    public void ReturningToSavedValueMeansNoChange()
    {
        WithViewModel((vm, _) =>
        {
            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);
            vm.Lighting.Brightness = 35;
            vm.Lighting.Brightness = 80;

            Assert.False(vm.IsPresetChanged);
        });
    }

    [Fact]
    public void RevertBringsSavedLightingBack()
    {
        WithViewModel((vm, _) =>
        {
            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);
            vm.Lighting.Brightness = 35;
            vm.RevertPresetCommand.Execute(null);

            Assert.False(vm.IsPresetChanged);
            Assert.Equal(80, vm.Lighting.Brightness);
        });
    }

    [Fact]
    public void UndoReturnsLightingAndPreset()
    {
        WithViewModel((vm, _) =>
        {
            var first = vm.Profiles[0];
            var second = vm.Profiles[1];

            Assert.False(vm.UndoCommand.CanExecute(null));

            vm.ApplyProfileCommand.Execute(first);
            vm.ApplyProfileCommand.Execute(second);

            // Ползунок тянут одним движением: отменяется всё движение сразу
            vm.Lighting.Brightness = 50;
            vm.Lighting.Brightness = 45;

            vm.UndoCommand.Execute(null);

            Assert.Equal(20, vm.Lighting.Brightness);
            Assert.Same(second, vm.ActivePreset);
            Assert.False(vm.IsPresetChanged);

            vm.UndoCommand.Execute(null);

            Assert.Equal(80, vm.Lighting.Brightness);
            Assert.True(first.IsActive);

            vm.UndoCommand.Execute(null);

            Assert.Equal(100, vm.Lighting.Brightness);
            Assert.Null(vm.ActivePreset);
            Assert.False(vm.UndoCommand.CanExecute(null));
        });
    }

    [Fact]
    public void MatchingGroupIsUndoneOnAllDevices()
    {
        WithViewModel((vm, config) =>
        {
            vm.Devices.Items.Single(i => i.Device.Id == "b").Device.Connect(new FakeLed("b"), isLightingEnabled: false);
            vm.Lighting.Reload();

            vm.StartGroupCommand.Execute(null);
            vm.ToggleInGroup("b");

            config.EnsureDeviceLighting("a").Brightness = 60;
            vm.Lighting.MatchGroupCommand.Execute(null);
            Assert.Equal(60, config.EnsureDeviceLighting("b").Brightness);

            vm.UndoCommand.Execute(null);
            Assert.Equal(100, config.EnsureDeviceLighting("b").Brightness);
        });
    }

    [Fact]
    public void NextPresetGoesRoundAndTurnsLightOn()
    {
        WithViewModel((vm, _) =>
        {
            vm.Settings.LightingEnabled = false;

            foreach (var expected in new[] { 0, 1, 0 })
            {
                vm.NextPresetCommand.Execute(null);
                Assert.Same(vm.Profiles[expected], vm.ActivePreset);
            }

            Assert.False(vm.IsLightingOff);
        });
    }

    [Fact]
    public void ProgramPlaysItsPresetWhileRunning()
    {
        WithViewModel((vm, _) =>
        {
            vm.ApplyProfileCommand.Execute(vm.Profiles[0]);

            vm.Games.Check(Running("explorer", "VLC"));

            Assert.Same(vm.Profiles[1], vm.ActivePreset);
            Assert.Equal(20, vm.Lighting.Brightness);

            // Правка во время игры остаётся до её конца
            vm.Lighting.Brightness = 25;
            vm.Games.Check(Running("vlc"));
            Assert.Equal(25, vm.Lighting.Brightness);

            vm.Games.Check(Running("explorer"));

            Assert.Same(vm.Profiles[0], vm.ActivePreset);
            Assert.Equal(80, vm.Lighting.Brightness);
            Assert.False(vm.UndoCommand.CanExecute(null));
        }, withProgram: true);
    }

    [Fact]
    public void SwitchedOffProgramChangesNothing()
    {
        WithViewModel((vm, config) =>
        {
            config.Programs[0].IsEnabled = false;
            vm.Games.Check(Running("vlc"));

            Assert.Null(vm.ActivePreset);
        }, withProgram: true);
    }

    [Fact]
    public void MatchPresetWinsOverProgram()
    {
        WithViewModel((vm, config) =>
        {
            config.Dota.IsProfileSwitchEnabled = true;
            config.Dota.ProfileId = config.Profiles[0].Id;

            vm.Games.Check(Running("vlc"));
            SetInMatch(vm, true);
            Assert.Same(vm.Profiles[0], vm.ActivePreset);

            // Матч кончился, программа ещё запущена
            SetInMatch(vm, false);
            Assert.Same(vm.Profiles[1], vm.ActivePreset);

            vm.Games.Check(Running());
            Assert.Null(vm.ActivePreset);
            Assert.Equal(100, vm.Lighting.Brightness);
        }, withProgram: true);
    }

    [Fact]
    public void LightingStaysAfterMatchWhenRestoreIsOff()
    {
        WithViewModel((vm, config) =>
        {
            config.Dota.IsProfileSwitchEnabled = true;
            config.Dota.RestoreAfterMatch = false;
            config.Dota.ProfileId = config.Profiles[0].Id;

            SetInMatch(vm, true);
            SetInMatch(vm, false);

            Assert.Same(vm.Profiles[0], vm.ActivePreset);
            Assert.Equal(80, vm.Lighting.Brightness);
        });
    }

    [Fact]
    public void ScheduleTurnsPresetOnOnceAtItsTime()
    {
        WithViewModel((vm, config) =>
        {
            vm.Schedule.AddCommand.Execute(null);
            vm.Schedule.Items[0].TimeText = "21.00";
            Assert.Equal("21:00", config.Schedule[0].Time);

            vm.Settings.LightingEnabled = false;

            vm.CheckClock(Evening);
            Assert.Null(vm.ActivePreset);

            // Приложение не проверяло время ровно в девять: компьютер спал
            vm.CheckClock(Evening.AddHours(2));
            Assert.Same(vm.Profiles[0], vm.ActivePreset);
            Assert.True(vm.Settings.LightingEnabled);

            vm.ApplyProfileCommand.Execute(vm.Profiles[1]);
            vm.CheckClock(Evening.AddHours(2.1));
            Assert.Same(vm.Profiles[1], vm.ActivePreset);
        });
    }

    [Fact]
    public void LateTurnOffIsSkipped()
    {
        WithViewModel((vm, config) =>
        {
            vm.Schedule.AddCommand.Execute(null);
            vm.Schedule.Items[0].TimeText = "21:00";
            vm.Schedule.Items[0].Action = vm.Schedule.Actions.Last();
            Assert.Null(config.Schedule[0].ProfileId);

            vm.CheckClock(Evening);
            vm.CheckClock(Evening.AddHours(2));
            Assert.True(vm.Settings.LightingEnabled);

            vm.CheckClock(Evening.AddDays(1));
            vm.CheckClock(Evening.AddDays(1).AddMinutes(61));
            Assert.False(vm.Settings.LightingEnabled);
        });
    }

    [Fact]
    public void ScheduledPresetWaitsForGameToEnd()
    {
        WithViewModel((vm, _) =>
        {
            vm.Schedule.AddCommand.Execute(null);
            vm.CheckClock(Evening);
            vm.Games.Check(Running("vlc"));

            vm.CheckClock(Evening.AddMinutes(61));
            Assert.Same(vm.Profiles[1], vm.ActivePreset);

            vm.Games.Check(Running());
            Assert.Same(vm.Profiles[0], vm.ActivePreset);
            Assert.Equal(80, vm.Lighting.Brightness);
        }, withProgram: true);
    }

    [Fact]
    public void WrongTimeKeepsPreviousOne()
    {
        WithViewModel((vm, _) =>
        {
            vm.Schedule.AddCommand.Execute(null);
            vm.Schedule.Items[0].TimeText = "вечером";
            vm.Schedule.Items[0].TimeText = "25:00";

            Assert.Equal("21:00", vm.Schedule.Items[0].TimeText);
        });
    }

    [Fact]
    public void SleepTimerTurnsLightOffAndStops()
    {
        WithViewModel((vm, _) =>
        {
            vm.SleepTimer.StartCommand.Execute(vm.SleepTimer.Options[0]);
            Assert.True(vm.SleepTimer.IsRunning);

            vm.CheckClock(DateTime.Now.AddMinutes(14));
            Assert.True(vm.Settings.LightingEnabled);

            vm.CheckClock(DateTime.Now.AddMinutes(16));
            Assert.False(vm.Settings.LightingEnabled);
            Assert.False(vm.SleepTimer.IsRunning);
        });
    }

    [Fact]
    public void TurningLightOffCancelsSleepTimer()
    {
        WithViewModel((vm, _) =>
        {
            vm.SleepTimer.StartCommand.Execute(vm.SleepTimer.Options[0]);
            vm.ToggleLightingCommand.Execute(null);

            Assert.False(vm.SleepTimer.IsRunning);
        });
    }

    [Fact]
    public void LogTabsUseOwnDeviceNames()
    {
        WithViewModel((vm, _) =>
        {
            DeviceLog.WriteDevice("a", "ELK-BLE", "проверка названия вкладки");
            vm.RenameDevice("a", "Лента за столом");
            vm.Settings.Log.SetVisible(true);
            vm.Settings.Log.SetVisible(false);

            Assert.Equal("Лента за столом", vm.Settings.Log.Tabs.Single(t => t.Id == "a").Name);
        });
    }

    private static int BrightnessIn(ProfileOption preset)
    {
        return preset.Settings.DeviceLighting.Single(l => l.DeviceId == "a").Brightness;
    }

    private static HashSet<string> Running(params string[] names)
    {
        return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Матч начинается и заканчивается сообщением игры из чужого потока; здесь — сразу в потоке окна.
    /// </summary>
    private static void SetInMatch(MainViewModel vm, bool isInMatch)
    {
        typeof(MainViewModel).GetMethod("OnDotaMatchChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, [isInMatch]);
    }

    /// <summary>
    /// Две ленты «a» и «b» с яркостью 100 % и два пресета: в первом яркость 80 %, во втором 20 %. Открыта подключённая «a».
    /// </summary>
    private static void WithViewModel(Action<MainViewModel, AppConfig> test, bool withProgram = false)
    {
        var config = new AppConfig();

        foreach (var id in new[] { "a", "b" })
        {
            config.Devices.Add(new DeviceConfig { Id = id, Name = "ELK-BLE" });
            config.EnsureDeviceLighting(id);
        }

        foreach (var brightness in new[] { 80, 20 })
        {
            var profile = config.SaveProfile($"Яркость {brightness}");

            foreach (var lighting in profile.DeviceLighting)
                lighting.Brightness = brightness;
        }

        if (withProgram)
            config.Programs.Add(new ProgramConfig { ProcessName = "vlc", Title = "VLC", ProfileId = config.Profiles[1].Id });

        UiThread.Invoke(() =>
        {
            var vm = new MainViewModel(config);

            try
            {
                vm.Devices.Items.Single(i => i.Device.Id == "a").Device.Connect(new FakeLed("a"), isLightingEnabled: false);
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
