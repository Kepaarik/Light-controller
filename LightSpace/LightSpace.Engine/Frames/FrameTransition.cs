using LightSpace.Core;
using static LightSpace.Engine.Effects.EffectMath;

namespace LightSpace.Engine.Frames;

/// <summary>
/// Плавная смена подсветки одного устройства: прежний кадр за полсекунды перетекает в то, что играет теперь.
/// Живёт в потоке кадров, у каждого устройства своя.
/// </summary>
public sealed class FrameTransition
{
    /// <summary>
    /// Сколько секунд длится перетекание.
    /// </summary>
    public const double Length = 0.5;

    // Последний кадр устройства и кадр, с которого началось перетекание; null — кадра ещё не было или перетекания нет
    private (RgbColor[] Colors, int Brightness)? _shown;
    private (RgbColor[] Colors, int Brightness)? _from;

    private double _elapsed;

    /// <summary>
    /// Подсветка сменилась: следующие кадры перетекают из того, что устройство показывает сейчас.
    /// </summary>
    public void Start()
    {
        _from = _shown;
        _elapsed = 0;
    }

    /// <summary>
    /// Устройство показывает не кадры, а свой встроенный эффект: следующая подсветка разгорится из темноты.
    /// </summary>
    public void Forget()
    {
        _shown = ([], 0);
        _from = null;
    }

    /// <summary>
    /// Проходит seconds секунд с прошлого кадра.
    /// </summary>
    public void Advance(double seconds)
    {
        _elapsed += seconds;

        if (_elapsed >= Length)
            _from = null;
    }

    /// <summary>
    /// Кадр, который нужно показать сейчас: смесь прежнего кадра и нового, а без перетекания — сам новый кадр.
    /// Исходный массив не меняется.
    /// </summary>
    public (RgbColor[] Colors, int Brightness) Apply(RgbColor[] colors, int brightness)
    {
        if (_from is { } from)
            (colors, brightness) = Blend(from.Colors, from.Brightness, colors, brightness, _elapsed / Length);

        _shown = (colors, brightness);

        return (colors, brightness);
    }

    private static (RgbColor[] Colors, int Brightness) Blend(RgbColor[] from, int fromBrightness, RgbColor[] to, int toBrightness, double t)
    {
        t = Smooth(t);

        var brightness = fromBrightness + (toBrightness - fromBrightness) * t;

        // Цвет весит столько, сколько в нём сейчас света: из темноты устройство разгорается сразу новым цветом
        var weight = brightness > 0 ? toBrightness * t / brightness : 1;
        var colors = new RgbColor[to.Length];

        // У устройства могло смениться число светодиодов: недостающие берут цвет последнего
        for (var i = 0; i < colors.Length; i++)
            colors[i] = from.Length > 0 ? Mix(from[Math.Min(i, from.Length - 1)], to[i], weight) : to[i];

        return (colors, (int)Math.Round(brightness));
    }
}
