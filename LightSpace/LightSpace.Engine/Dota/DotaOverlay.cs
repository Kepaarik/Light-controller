using System.Diagnostics;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Space;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Неизменяемая копия настроек синхронизации с Dota 2 для потока кадров.
/// </summary>
/// <param name="ShowBars">Показывать здоровье и ману героя полосками.</param>
/// <param name="Events">Цвета вспышек включённых событий.</param>
public sealed record DotaOverlaySettings(bool ShowBars, RgbColor Health, RgbColor Mana, IReadOnlyDictionary<DotaEventKind, RgbColor> Events)
{
    /// <summary>
    /// Копия настроек; null — синхронизация выключена и подсветку трогать не нужно.
    /// </summary>
    public static DotaOverlaySettings? From(DotaConfig config)
    {
        if (!config.IsEnabled)
            return null;

        var events = config.Events
            .Where(e => e.IsEnabled)
            .ToDictionary(e => e.Kind, e => RgbColor.TryParse(e.Color, out var color) ? color : RgbColor.White);

        return new DotaOverlaySettings(config.ShowBars, Parse(config.HealthColor), Parse(config.ManaColor), events);
    }

    private static RgbColor Parse(string hex)
    {
        return RgbColor.TryParse(hex, out var color) ? color : RgbColor.White;
    }
}

/// <summary>
/// Накладывает на кадр устройства то, что происходит в матче Dota 2: полоски здоровья и маны и вспышки на события.
/// </summary>
public static class DotaOverlay
{
    // Устройство одного цвета не может показать количество, поэтому здоровье на нём — яркость, но не темнее этой
    private const int SingleDeviceMinBrightness = 12;

    // Сколько секунд вспышка урона горит, не слабея: удары, которые идут чаще, сливаются в ровный свет, а не мигают
    private const double DamageHold = 1;

    /// <summary>
    /// Кадр устройства с наложенным матчем; исходный массив не меняется. Без матча возвращается он же.
    /// </summary>
    public static RgbColor[] Apply(RgbColor[] colors, DeviceGeometry geometry, DotaOverlaySettings settings, DotaGameState state,
        IReadOnlyList<DotaPulse> pulses, long now)
    {
        var frame = (RgbColor[])colors.Clone();
        var isChanged = false;

        if (settings.ShowBars && state.IsInMatch && state.HasHero)
        {
            DrawBars(frame, geometry, settings, state);
            isChanged = true;
        }

        // Урон — первым: в бою он горит почти всё время и закрыл бы собой остальные вспышки
        foreach (var pulse in pulses.OrderBy(p => p.Kind != DotaEventKind.Damage))
        {
            // Урон мигает только на устройствах одного цвета: на адресных здоровье и так видно на полоске
            if (pulse.Kind == DotaEventKind.Damage && geometry.IsAddressable)
                continue;

            if (settings.Events.TryGetValue(pulse.Kind, out var color) && Strength(pulse, now) is var strength and > 0)
            {
                Flash(frame, geometry, color, strength);
                isChanged = true;
            }
        }

        return isChanged ? frame : colors;
    }

    /// <summary>
    /// Насколько вспышка сейчас заметна: от 1 в первый миг до 0, когда она догорела.
    /// </summary>
    public static double Strength(DotaPulse pulse, long now)
    {
        var elapsed = Stopwatch.GetElapsedTime(pulse.StartedAt, now).TotalSeconds;
        var length = LengthOf(pulse.Kind);
        var hold = pulse.Kind == DotaEventKind.Damage ? DamageHold : 0;

        return elapsed < 0 || elapsed >= length ? 0 : Math.Min(1, (length - elapsed) / (length - hold));
    }

    /// <summary>
    /// Сколько секунд горит вспышка события.
    /// </summary>
    public static double LengthOf(DotaEventKind kind)
    {
        return kind switch
        {
            DotaEventKind.Death => 3,
            DotaEventKind.UltimateReady => 1.5,
            DotaEventKind.Damage => 2,
            _ => 4
        };
    }

    /// <summary>
    /// Здоровье — верхняя половина клавиатуры, мана — нижняя; на ленте — здоровье вдоль всей ленты, устройство одного цвета
    /// светится цветом здоровья тем ярче, чем его больше.
    /// </summary>
    private static void DrawBars(RgbColor[] frame, DeviceGeometry geometry, DotaOverlaySettings settings, DotaGameState state)
    {
        if (!geometry.IsAddressable)
        {
            frame[0] = settings.Health.Scale(Math.Max(SingleDeviceMinBrightness, (int)Math.Round(state.HealthFraction * 100)));
            return;
        }

        for (var i = 0; i < geometry.Points.Count && i < frame.Length; i++)
        {
            if (geometry.Points[i] is not { } point)
                continue;

            var isKeyboard = !geometry.IsLinear;
            var isMana = isKeyboard && point.Y >= geometry.Height / 2;

            var fraction = isMana ? state.ManaFraction : state.HealthFraction;
            var color = isMana ? settings.Mana : settings.Health;
            var position = isKeyboard ? point.X / geometry.Width : point.X;

            // Здоровье и мана — число горящих светодиодов; ушедшая часть полностью гаснет
            frame[i] = position < fraction ? color : RgbColor.Black;
        }
    }

    /// <summary>
    /// Подмешивает цвет вспышки ко всем светодиодам устройства.
    /// </summary>
    private static void Flash(RgbColor[] frame, DeviceGeometry geometry, RgbColor color, double strength)
    {
        if (!geometry.IsAddressable)
        {
            frame[0] = Mix(frame[0], color, strength);
            return;
        }

        for (var i = 0; i < geometry.Points.Count && i < frame.Length; i++)
        {
            if (geometry.Points[i] != null)
                frame[i] = Mix(frame[i], color, strength);
        }
    }

    private static RgbColor Mix(RgbColor from, RgbColor to, double amount)
    {
        return new RgbColor(
            (byte)Math.Round(from.R + (to.R - from.R) * amount),
            (byte)Math.Round(from.G + (to.G - from.G) * amount),
            (byte)Math.Round(from.B + (to.B - from.B) * amount));
    }
}
