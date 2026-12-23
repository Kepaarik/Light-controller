using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Frames;

namespace LightSpace.Tests;

/// <summary>
/// Плавная смена подсветки и сравнение того, что играет, с пресетом.
/// </summary>
public sealed class FrameTransitionTests
{
    private static readonly RgbColor Red = new(255, 0, 0);
    private static readonly RgbColor Blue = new(0, 0, 255);

    [Fact]
    public void FirstFrameIsShownAtOnce()
    {
        var transition = new FrameTransition();

        transition.Start();

        Assert.Equal((Red, 80), Show(transition, Red, 80));
    }

    [Fact]
    public void NewLightingFlowsFromThePreviousOne()
    {
        var transition = new FrameTransition();

        Show(transition, Red, 100);
        transition.Start();

        Assert.Equal((Red, 100), Show(transition, Blue, 100));

        transition.Advance(FrameTransition.Length / 2);
        var (color, brightness) = Show(transition, Blue, 100);

        Assert.Equal(100, brightness);
        Assert.InRange(color.R, 120, 135);
        Assert.InRange(color.B, 120, 135);

        transition.Advance(FrameTransition.Length / 2);
        Assert.Equal((Blue, 100), Show(transition, Blue, 100));
    }

    [Fact]
    public void LightComesFromDarknessInItsOwnColor()
    {
        var transition = new FrameTransition();

        Show(transition, Red, 100);

        // Играл встроенный эффект: какие цвета были на устройстве, неизвестно
        transition.Forget();
        transition.Start();
        transition.Advance(FrameTransition.Length / 2);

        var (color, brightness) = Show(transition, Blue, 100);

        Assert.Equal(Blue, color);
        Assert.InRange(brightness, 45, 55);
    }

    [Fact]
    public void WithoutStartFramesAreNotMixed()
    {
        var transition = new FrameTransition();

        Show(transition, Red, 100);

        // Цвет тянут на кольце: он меняется сразу
        Assert.Equal((Blue, 40), Show(transition, Blue, 40));
    }

    [Fact]
    public void SameLightingIgnoresSettingsThatDoNotPlay()
    {
        var saved = DeviceLightingConfig.For("a", new ContentConfig(), 100);
        var playing = saved.Clone();

        playing.Content.Music.Input = AudioInputKind.Microphone;
        Assert.True(playing.PlaysSameAs(saved));

        playing.Brightness = 90;
        Assert.False(playing.PlaysSameAs(saved));

        playing.Brightness = 100;
        playing.Content.Kind = ContentKind.Music;
        Assert.False(playing.PlaysSameAs(saved));
    }

    [Fact]
    public void SameLightingIgnoresOrderOfEffectSettings()
    {
        var first = DeviceLightingConfig.For("a", new ContentConfig(), 100);
        var second = first.Clone();
        var id = first.Content.EffectId;

        first.Content.Effects[id] = new EffectValuesConfig { Numbers = { ["speed"] = 2, ["size"] = 3 } };
        second.Content.Effects[id] = new EffectValuesConfig { Numbers = { ["size"] = 3, ["speed"] = 2 } };

        Assert.True(first.PlaysSameAs(second));

        second.Content.Effects[id].Numbers["size"] = 4;
        Assert.False(first.PlaysSameAs(second));
    }

    private static (RgbColor Color, int Brightness) Show(FrameTransition transition, RgbColor color, int brightness)
    {
        var (colors, shown) = transition.Apply([color], brightness);

        return (colors[0], shown);
    }
}
