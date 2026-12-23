using System.Collections.Concurrent;
using LightSpace.Core;
using LightSpace.Engine.Output;

namespace LightSpace.Tests;

/// <summary>
/// Вывод на устройство: какие одинаковые кадры уходят на устройство, а какие пропускаются.
/// </summary>
public sealed class DeviceOutputTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(2);

    [Fact]
    public void SameFrameIsSkippedByDefault()
    {
        using var output = new DeviceOutput(new FakeLed("a"), isEnabled: true);

        var sent = SubmitSameFrameThreeTimes(output);

        Assert.Equal(1, sent);
    }

    [Fact]
    public void SameFrameIsSentToDeviceThatCannotSkipIt()
    {
        using var output = new DeviceOutput(new EveryFrameLed("a"), isEnabled: true);

        var sent = SubmitSameFrameThreeTimes(output);

        Assert.Equal(3, sent);
    }

    [Fact]
    public async Task PowerGoesFirstAndResetGoesBeforeTheFrameOfTheNewEffect()
    {
        var device = new RecordingLed();
        using var output = new DeviceOutput(device, isEnabled: true);

        output.Submit(OutputFrame.Solid(new RgbColor(255, 0, 0), 100));

        await WaitForCommandsAsync(device, 2);

        output.Reset();
        output.Submit(OutputFrame.Solid(new RgbColor(0, 255, 0), 100));

        await WaitForCommandsAsync(device, 4);

        Assert.Equal(new[] { "power", "color", "reset", "color" }, device.Commands.ToArray());
    }

    [Fact]
    public async Task DeviceConnectedWhileLightingIsOffIsSwitchedOff()
    {
        var device = new RecordingLed();
        using var output = new DeviceOutput(device, isEnabled: false);

        output.Submit(OutputFrame.Solid(new RgbColor(255, 0, 0), 100));

        await WaitForCommandsAsync(device, 1);

        Assert.Equal(new[] { "power off" }, device.Commands.ToArray());
    }

    private static async Task WaitForCommandsAsync(RecordingLed device, int count)
    {
        var deadline = DateTime.UtcNow + WaitLimit;

        while (device.Commands.Count < count && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        Assert.True(device.Commands.Count >= count, $"Команд дошло {device.Commands.Count} из {count}: {string.Join(", ", device.Commands)}");
    }

    /// <summary>
    /// Кладёт один и тот же кадр три раза, каждый раз дожидаясь, пока ящик опустеет. Возвращает, сколько кадров ушло.
    /// </summary>
    private static long SubmitSameFrameThreeTimes(DeviceOutput output)
    {
        var frame = OutputFrame.Solid(new RgbColor(255, 0, 0), 100);

        for (var i = 0; i < 3; i++)
        {
            var before = output.Diagnostics.SentFrames;

            output.Submit(frame);

            // Пропущенный кадр счётчик не меняет — ждём либо отправки, либо интервала устройства с запасом
            var deadline = DateTime.UtcNow + (i == 0 ? WaitLimit : TimeSpan.FromMilliseconds(300));

            while (output.Diagnostics.SentFrames == before && DateTime.UtcNow < deadline)
                Thread.Sleep(5);
        }

        return output.Diagnostics.SentFrames;
    }

    /// <summary>
    /// Устройство, которому нужен каждый кадр, даже одинаковый.
    /// </summary>
    private sealed class EveryFrameLed : FakeLed
    {
        public EveryFrameLed(string id) : base(id)
        {
        }

        public override bool CanSkipSameFrames => false;
    }

    /// <summary>
    /// Устройство, которое запоминает, какие команды ему пришли и в каком порядке; кадры принимает без пауз.
    /// </summary>
    private sealed class RecordingLed : FakeLed
    {
        public RecordingLed() : base("recording")
        {
        }

        public ConcurrentQueue<string> Commands { get; } = new();

        public override bool NeedsPowerOnAtStart => true;

        public override TimeSpan MinFrameInterval => TimeSpan.Zero;

        public override Task SetPowerAsync(bool isOn, CancellationToken ct = default)
        {
            Commands.Enqueue(isOn ? "power" : "power off");

            return Task.CompletedTask;
        }

        public override Task SetColorAsync(RgbColor color, int brightness, CancellationToken ct = default)
        {
            Commands.Enqueue("color");

            return Task.CompletedTask;
        }

        public override Task ResetAsync(CancellationToken ct = default)
        {
            Commands.Enqueue("reset");

            return Task.CompletedTask;
        }
    }
}
