using System.Diagnostics;
using LightSpace.Core.Config;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Событие матча, на которое откликается подсветка.
/// </summary>
/// <param name="StartedAt">Когда событие случилось, в отсчётах <see cref="Stopwatch.GetTimestamp"/>.</param>
public sealed record DotaPulse(DotaEventKind Kind, long StartedAt);

/// <summary>
/// Последнее известное состояние матча Dota 2 и события, которые в нём случились. Пишет приёмник состояния, читает
/// поток кадров: чтение не ждёт и работает из любого потока.
/// </summary>
public sealed class DotaFeed
{
    // Игра шлёт состояние раз в несколько секунд, даже когда ничего не меняется; тишина дольше — игру закрыли
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(15);

    // События старше этого уже никому не нужны: цвет самого долгого уходит раньше
    private static readonly TimeSpan PulseLifetime = TimeSpan.FromSeconds(10);

    private readonly object _lock = new();

    private DotaGameState _state = DotaGameState.None;
    private DotaPulse[] _pulses = Array.Empty<DotaPulse>();
    private DotaBars? _bars;
    private long _receivedAt;
    private bool _hasReceived;

    /// <summary>
    /// Матч начался или закончился (в том числе игру закрыли). Вызывается в потоке, который сообщил состояние.
    /// </summary>
    public event Action<bool>? MatchChanged;

    /// <summary>
    /// Последнее состояние; без матча, пока игра молчит.
    /// </summary>
    public DotaGameState State => Volatile.Read(ref _state);

    /// <summary>
    /// События последних секунд.
    /// </summary>
    public IReadOnlyList<DotaPulse> Pulses => Volatile.Read(ref _pulses);

    /// <summary>
    /// Здоровье и мана для полосок; null — героя в матче нет.
    /// </summary>
    public DotaBars? Bars => Volatile.Read(ref _bars);

    /// <summary>
    /// Игра присылала состояние недавно.
    /// </summary>
    public bool IsConnected
    {
        get
        {
            lock (_lock)
                return _hasReceived && Stopwatch.GetElapsedTime(_receivedAt) < SilenceLimit;
        }
    }

    /// <summary>
    /// Принимает присланное состояние: ищет события между ним и прежним.
    /// </summary>
    public void Update(DotaGameState next, long now)
    {
        bool? matchChanged = null;

        lock (_lock)
        {
            var previous = _state;

            _hasReceived = true;
            _receivedAt = now;

            var pulses = _pulses.Where(p => Stopwatch.GetElapsedTime(p.StartedAt, now) < PulseLifetime).ToList();

            // Мана у границы или оглушение то дают, то отнимают ультимейт: о готовности сообщается не чаще раза в PulseLifetime
            var events = EventsBetween(previous, next)
                .Where(kind => kind != DotaEventKind.UltimateReady || pulses.All(p => p.Kind != DotaEventKind.UltimateReady))
                .ToList();

            pulses.AddRange(events.Select(kind => new DotaPulse(kind, now)));

            Volatile.Write(ref _pulses, pulses.ToArray());
            Volatile.Write(ref _bars, DotaBars.Next(_bars, next, now));
            Volatile.Write(ref _state, next);

            if (previous.IsInMatch != next.IsInMatch)
                matchChanged = next.IsInMatch;
        }

        if (matchChanged is { } isInMatch)
            MatchChanged?.Invoke(isInMatch);
    }

    /// <summary>
    /// Если игра давно молчит, считает, что матча нет.
    /// </summary>
    public void Expire(long now)
    {
        bool wasInMatch;

        lock (_lock)
        {
            if (!_hasReceived || Stopwatch.GetElapsedTime(_receivedAt, now) < SilenceLimit)
                return;

            wasInMatch = _state.IsInMatch;

            _hasReceived = false;

            Volatile.Write(ref _state, DotaGameState.None);
            Volatile.Write(ref _bars, null);
            Volatile.Write(ref _pulses, Array.Empty<DotaPulse>());
        }

        if (wasInMatch)
            MatchChanged?.Invoke(false);
    }

    /// <summary>
    /// Забывает всё, что знал о матче, например когда синхронизацию выключили.
    /// </summary>
    public void Reset()
    {
        bool wasInMatch;

        lock (_lock)
        {
            wasInMatch = _state.IsInMatch;

            _hasReceived = false;

            Volatile.Write(ref _state, DotaGameState.None);
            Volatile.Write(ref _bars, null);
            Volatile.Write(ref _pulses, Array.Empty<DotaPulse>());
        }

        if (wasInMatch)
            MatchChanged?.Invoke(false);
    }

    /// <summary>
    /// События, которые случились между двумя состояниями одного матча.
    /// </summary>
    private static IEnumerable<DotaEventKind> EventsBetween(DotaGameState previous, DotaGameState next)
    {
        // Первое состояние матча ничего не сообщает: сравнивать его не с чем
        if (!previous.IsInMatch || !next.IsInMatch)
            yield break;

        if (!previous.IsNight && next.IsNight)
            yield return DotaEventKind.Night;

        if (previous.IsNight && !next.IsNight)
            yield return DotaEventKind.Day;

        if (!previous.HasHero || !next.HasHero)
            yield break;

        if (previous.IsAlive && !next.IsAlive)
            yield return DotaEventKind.Death;

        // Здоровье упало, а герой жив: получен урон (смерть — отдельное событие)
        if (previous.IsAlive && next.IsAlive && next.Health < previous.Health)
            yield return DotaEventKind.Damage;

        // Возрождение возвращает ультимейт сразу же — это не событие
        if (previous.IsAlive && next.IsAlive && !previous.IsUltimateReady && next.IsUltimateReady)
            yield return DotaEventKind.UltimateReady;
    }
}
