using LightSpace.Core;
using LightSpace.Engine.Effects;
using LightSpace.Engine.Space;

namespace LightSpace.Tests;

/// <summary>
/// Рисунок эффектов на ленте.
/// </summary>
public sealed class EffectTests
{
    [Fact]
    public void RainbowRunsInTheChosenDirection()
    {
        var rainbow = EffectLibrary.All.Single(e => e.Id == "rainbow");
        var strip = DeviceGeometry.Strip("a", 10);

        // Направление 0 — от начала ленты к концу; за 0,6 с радуга в одну длину ленты проходит один светодиод из десяти
        var values = new EffectValues(new Dictionary<string, double> { ["direction"] = 0, ["scale"] = 1 }, new Dictionary<string, RgbColor>());

        var before = EffectRenderer.Render(rainbow, values, strip, 0);
        var after = EffectRenderer.Render(rainbow, values, strip, 0.6);

        for (var i = 1; i < after.Length; i++)
            AssertSameColor(before[i - 1], after[i]);
    }

    /// <summary>
    /// Цвета совпадают с точностью до округления канала.
    /// </summary>
    private static void AssertSameColor(RgbColor expected, RgbColor actual)
    {
        Assert.InRange(actual.R - expected.R, -1, 1);
        Assert.InRange(actual.G - expected.G, -1, 1);
        Assert.InRange(actual.B - expected.B, -1, 1);
    }
}
