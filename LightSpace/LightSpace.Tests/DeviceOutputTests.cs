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
    public void LedTestHoldsEffectFramesAndReturnsThemAfterwards()
    {
        var device = new RecordingLed("a");
        using var output = new DeviceOutput(device, isEnabled: true);

        var effect = new RgbColor(255, 0, 0);
        var test = new RgbColor(0, 0, 255);
        var later = new RgbColor(0, 255, 0);

        output.Submit(OutputFrame.Solid(effect, 100));
        WaitForColor(device, effect);

        // Во время теста кадры эффекта не перебивают тестовые
        output.BeginTest();
        output.SubmitTest(OutputFrame.Solid(test, 100));
        WaitForColor(device, test);

        output.Submit(OutputFrame.Solid(later, 100));
        Thread.Sleep(200);

        Assert.Equal(test, device.LastColor);

        // После теста устройство показывает последний кадр эффекта
        output.EndTest();
        WaitForColor(device, later);
    }

    private static void WaitForColor(RecordingLed device, RgbColor color)
    {
        var deadline = DateTime.UtcNow + WaitLimit;

        while (device.LastColor != color && DateTime.UtcNow < deadline)
            Thread.Sleep(5);

        Assert.Equal(color, device.LastColor);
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
    /// Устройство, которое запоминает последний показанный цвет.
    /// </summary>
    private sealed class RecordingLed : FakeLed
    {
        private readonly object _sync = new();
        private RgbColor _lastColor;

        public RecordingLed(string id) : base(id)
        {
        }

        public RgbColor LastColor
        {
            get
            {
                lock (_sync)
                    return _lastColor;
            }
        }

        public override Task SetColorAsync(RgbColor color, int brightness, CancellationToken ct = default)
        {
            lock (_sync)
                _lastColor = color;

            return Task.CompletedTask;
        }
    }
}
