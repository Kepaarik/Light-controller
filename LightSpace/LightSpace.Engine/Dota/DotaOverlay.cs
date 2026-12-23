using System.Diagnostics;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Space;
using static LightSpace.Engine.Effects.EffectMath;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Неизменяемая копия настроек синхронизации с Dota 2 для потока кадров.
/// </summary>
/// <param name="ShowBars">Показывать здоровье и ману героя полосками.</param>
/// <param name="Events">Цвета включённых событий.</param>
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
/// Накладывает на кадр устройства то, что происходит в матче Dota 2: полоски здоровья и маны и цвета событий.
/// </summary>
public static class DotaOverlay
{
    // Устройство одного цвета не может показать количество, поэтому здоровье на нём — яркость, но не темнее этой
    private const double SingleDeviceMinBrightness = 0.12;

    // За сколько секунд цвет события наплывает и за сколько уходит: резкой вспышки нет ни в начале, ни в конце.
    // Удары, которые идут чаще раза в секунду, при этом сливаются в ровный свет
    private const double RiseTime = 0.6;
    private const double FadeTime = 1.5;

    // Ширина мягкого края полоски на клавиатуре — примерно одна клавиша
    private const double KeyboardEdge = 0.05;

    /// <summary>
    /// Кадр устройства с наложенным матчем; исходный массив не меняется. Без матча возвращается он же.
    /// </summary>
    public static RgbColor[] Apply(RgbColor[] colors, DeviceGeometry geometry, DotaOverlaySettings settings, DotaBars? bars,
        IReadOnlyList<DotaPulse> pulses, long now)
    {
        var frame = (RgbColor[])colors.Clone();
        var isChanged = false;

        if (settings.ShowBars && bars != null)
        {
            DrawBars(frame, geometry, settings, bars.HealthAt(now), bars.ManaAt(now));
            isChanged = true;
        }

        // Урон — первым: в бою он горит почти всё время и закрыл бы собой остальные события
        foreach (var pulse in pulses.OrderBy(p => p.Kind != DotaEventKind.Damage))
        {
            // Урон виден только на устройствах одного цвета: на адресных здоровье и так видно на полоске
            if (pulse.Kind == DotaEventKind.Damage && geometry.IsAddressable)
                continue;

            if (settings.Events.TryGetValue(pulse.Kind, out var color) && Strength(pulse, now) is var strength and > 0)
            {
                Blend(frame, geometry, color, strength);
                isChanged = true;
            }
        }

        return isChanged ? frame : colors;
    }

    /// <summary>
    /// Насколько цвет события сейчас заметен: плавно растёт от 0 до 1, держится и плавно уходит в 0.
    /// </summary>
    public static double Strength(DotaPulse pulse, long now)
    {
        var elapsed = Stopwatch.GetElapsedTime(pulse.StartedAt, now).TotalSeconds;
        var left = LengthOf(pulse.Kind) - elapsed;

        return Smooth(Math.Min(elapsed / RiseTime, left / FadeTime));
    }

    /// <summary>
    /// Сколько секунд виден цвет события.
    /// </summary>
    public static double LengthOf(DotaEventKind kind)
    {
        return kind switch
        {
            DotaEventKind.Death => 4,
            DotaEventKind.UltimateReady or DotaEventKind.Damage => 3,
            _ => 5
        };
    }

    /// <summary>
    /// Здоровье — верхняя половина клавиатуры, мана — нижняя; на ленте — здоровье вдоль всей ленты, устройство одного цвета
    /// светится цветом здоровья тем ярче, чем его больше.
    /// </summary>
    private static void DrawBars(RgbColor[] frame, DeviceGeometry geometry, DotaOverlaySettings settings, double health, double mana)
    {
        if (!geometry.IsAddressable)
        {
            frame[0] = Dim(settings.Health, Math.Max(SingleDeviceMinBrightness, health));
            return;
        }

        var isKeyboard = !geometry.IsLinear;
        var edge = isKeyboard ? KeyboardEdge : 1.0 / geometry.Points.Count;

        for (var i = 0; i < geometry.Points.Count && i < frame.Length; i++)
        {
            if (geometry.Points[i] is not { } point)
                continue;

            var isMana = isKeyboard && point.Y >= geometry.Height / 2;

            var fraction = isMana ? mana : health;
            var color = isMana ? settings.Mana : settings.Health;
            var position = isKeyboard ? point.X / geometry.Width : point.X;

            // Здоровье и мана — число горящих светодиодов; ушедшая часть гаснет, а светодиод на границе горит частично,
            // поэтому полоска движется плавно, а не скачет по светодиоду
            frame[i] = Dim(color, (fraction - position) / edge + 0.5);
        }
    }

    /// <summary>
    /// Подмешивает цвет события ко всем светодиодам устройства.
    /// </summary>
    private static void Blend(RgbColor[] frame, DeviceGeometry geometry, RgbColor color, double strength)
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
}
