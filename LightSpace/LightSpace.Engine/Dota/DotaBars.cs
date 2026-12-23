using System.Diagnostics;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Здоровье и мана героя, какими их показывает подсветка: к новым значениям они перетекают, а не прыгают.
/// </summary>
/// <param name="HealthFrom">Доля здоровья, с которой началось перетекание.</param>
/// <param name="Health">Доля здоровья героя сейчас, от 0 до 1.</param>
/// <param name="ManaFrom">Доля маны, с которой началось перетекание.</param>
/// <param name="Mana">Доля маны героя сейчас, от 0 до 1.</param>
/// <param name="ChangedAt">Когда значения изменились, в отсчётах <see cref="Stopwatch.GetTimestamp"/>.</param>
public sealed record DotaBars(double HealthFrom, double Health, double ManaFrom, double Mana, long ChangedAt)
{
    // За сколько секунд полоска доходит до нового значения
    private const double FlowTime = 0.8;

    /// <summary>
    /// Полоски после нового состояния матча; null — героя нет и показывать нечего.
    /// </summary>
    public static DotaBars? Next(DotaBars? shown, DotaGameState state, long now)
    {
        if (!state.IsInMatch || !state.HasHero)
            return null;

        var health = state.HealthFraction;
        var mana = state.ManaFraction;

        if (shown == null)
            return new DotaBars(health, health, mana, mana, now);

        // Игра повторяет состояние и без изменений: начатое перетекание от этого не начинается заново
        if (shown.Health == health && shown.Mana == mana)
            return shown;

        return new DotaBars(shown.HealthAt(now), health, shown.ManaAt(now), mana, now);
    }

    /// <summary>
    /// Доля здоровья, которую подсветка показывает в момент now.
    /// </summary>
    public double HealthAt(long now) => Flow(HealthFrom, Health, now);

    /// <summary>
    /// Доля маны, которую подсветка показывает в момент now.
    /// </summary>
    public double ManaAt(long now) => Flow(ManaFrom, Mana, now);

    private double Flow(double from, double to, long now)
    {
        var left = 1 - Math.Clamp(Stopwatch.GetElapsedTime(ChangedAt, now).TotalSeconds / FlowTime, 0, 1);

        return to + (from - to) * left * left;
    }
}
