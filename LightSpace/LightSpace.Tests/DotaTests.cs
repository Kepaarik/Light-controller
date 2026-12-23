using System.Diagnostics;
using System.Net.Http;
using LightSpace.Core;
using LightSpace.Core.Config;
using LightSpace.Engine.Dota;
using LightSpace.Engine.Space;

namespace LightSpace.Tests;

/// <summary>
/// Синхронизация с Dota 2: разбор состояния игры, события матча, наложение на кадр и настройки.
/// </summary>
public sealed class DotaTests
{
    private const string InMatch = """
        {
          "map": { "game_state": "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS", "daytime": true, "nightstalker_night": false },
          "hero": { "alive": true, "health": 600, "max_health": 1200, "mana": 100, "max_mana": 400 },
          "abilities": {
            "ability0": { "ultimate": false, "can_cast": true, "cooldown": 0, "level": 1 },
            "ability5": { "ultimate": true, "can_cast": true, "cooldown": 0, "level": 1 }
          }
        }
        """;

    [Fact]
    public void ParserReadsHeroAndMap()
    {
        var state = DotaGsiParser.TryParse(InMatch)!;

        Assert.True(state.IsInMatch);
        Assert.True(state.HasHero);
        Assert.True(state.IsAlive);
        Assert.False(state.IsNight);
        Assert.True(state.IsUltimateReady);
        Assert.Equal(0.5, state.HealthFraction);
        Assert.Equal(0.25, state.ManaFraction);
    }

    [Fact]
    public void ParserTreatsDarkDaytimeAsNight()
    {
        var state = DotaGsiParser.TryParse("""{ "map": { "game_state": "DOTA_GAMERULES_STATE_PRE_GAME", "daytime": false } }""")!;

        Assert.True(state.IsInMatch);
        Assert.True(state.IsNight);
        Assert.False(state.HasHero);
    }

    [Fact]
    public void ParserSeesNoMatchInMenu()
    {
        var state = DotaGsiParser.TryParse("""{ "provider": { "name": "Dota 2" } }""")!;

        Assert.False(state.IsInMatch);
        Assert.False(state.HasHero);
    }

    [Fact]
    public void ParserSkipsUltimateOnCooldownAndGarbage()
    {
        const string onCooldown = """
            {
              "map": { "game_state": "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS", "daytime": true },
              "hero": { "alive": true, "health": 600, "max_health": 1200, "mana": 100, "max_mana": 400 },
              "abilities": { "ability5": { "ultimate": true, "can_cast": false, "cooldown": 30, "level": 1 } }
            }
            """;

        Assert.False(DotaGsiParser.TryParse(onCooldown)!.IsUltimateReady);
        Assert.Null(DotaGsiParser.TryParse("не json"));
        Assert.Null(DotaGsiParser.TryParse("[1, 2]"));
    }

    [Fact]
    public void FeedReportsDeathUltimateAndDayChange()
    {
        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();

        feed.Update(State(isAlive: true, isNight: false, isUltimateReady: false), now);
        Assert.Empty(feed.Pulses);

        feed.Update(State(isAlive: true, isNight: true, isUltimateReady: true), now + Seconds(1));
        Assert.Equal(new[] { DotaEventKind.Night, DotaEventKind.UltimateReady }, feed.Pulses.Select(p => p.Kind));

        feed.Update(State(isAlive: false, isNight: false, isUltimateReady: true), now + Seconds(2));
        Assert.Contains(feed.Pulses, p => p.Kind == DotaEventKind.Death);
        Assert.Contains(feed.Pulses, p => p.Kind == DotaEventKind.Day);
    }

    [Fact]
    public void DamageIsReportedOnlyWhenHeroLosesHealthAndStaysAlive()
    {
        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();
        var full = State(isAlive: true, isNight: false, isUltimateReady: false);

        feed.Update(full, now);
        feed.Update(full with { Health = 900 }, now + Seconds(1));
        Assert.Equal(new[] { DotaEventKind.Damage }, feed.Pulses.Select(p => p.Kind));

        // Лечение — не урон
        feed.Update(full with { Health = 950 }, now + Seconds(2));
        Assert.Single(feed.Pulses);

        // Смерть — своё событие, урона отдельно нет
        feed.Update(full with { Health = 0, IsAlive = false }, now + Seconds(3));
        Assert.Single(feed.Pulses, p => p.Kind == DotaEventKind.Damage);
        Assert.Contains(feed.Pulses, p => p.Kind == DotaEventKind.Death);
    }

    [Fact]
    public void DamageColorsOnlySingleColorDevices()
    {
        var settings = new DotaOverlaySettings(false, new RgbColor(0, 255, 0), new RgbColor(0, 0, 255),
            new Dictionary<DotaEventKind, RgbColor> { [DotaEventKind.Damage] = new RgbColor(255, 0, 0) });
        var now = Stopwatch.GetTimestamp();
        var pulse = new[] { new DotaPulse(DotaEventKind.Damage, now) };

        var single = DotaOverlay.Apply(new RgbColor[1], DeviceGeometry.Single("a"), settings, null, pulse, now + Seconds(1));
        var strip = DotaOverlay.Apply(new RgbColor[10], DeviceGeometry.Strip("b", 10), settings, null, pulse, now + Seconds(1));

        Assert.Equal(new RgbColor(255, 0, 0), single[0]);
        Assert.All(strip, c => Assert.Equal(RgbColor.Black, c));
    }

    [Fact]
    public void FrequentHitsMergeIntoSteadyColor()
    {
        var damage = new RgbColor(255, 0, 0);
        var settings = new DotaOverlaySettings(true, new RgbColor(0, 255, 0), new RgbColor(0, 0, 255),
            new Dictionary<DotaEventKind, RgbColor> { [DotaEventKind.Damage] = damage });

        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();
        var full = State(isAlive: true, isNight: false, isUltimateReady: false);
        var colors = new List<RgbColor>();

        feed.Update(full, now);

        // Бой: удар каждые 0,4 с, кадры — 20 раз в секунду; через 8 с после начала бой уже кончился
        for (var tick = 0; tick < 180; tick++)
        {
            var time = now + Seconds(1 + tick * 0.05);

            if (tick < 80 && tick % 8 == 0)
                feed.Update(full with { Health = 990 - tick * 10 }, time);

            colors.Add(DotaOverlay.Apply(new RgbColor[1], DeviceGeometry.Single("a"), settings, feed.Bars, feed.Pulses, time)[0]);
        }

        // Цвет урона наплыл и держится, пока идут удары
        Assert.All(colors.Skip(20).Take(60), c => Assert.InRange(c.R, 240, 255));

        // После боя возвращается цвет здоровья
        Assert.Equal(0, colors[^1].R);
        Assert.True(colors[^1].G > 0);

        AssertSmooth(colors);
    }

    [Theory]
    [InlineData(DotaEventKind.Death)]
    [InlineData(DotaEventKind.UltimateReady)]
    [InlineData(DotaEventKind.Night)]
    [InlineData(DotaEventKind.Day)]
    [InlineData(DotaEventKind.Damage)]
    public void EventColorFlowsInAndOut(DotaEventKind kind)
    {
        var color = new RgbColor(255, 0, 0);
        var settings = new DotaOverlaySettings(false, new RgbColor(0, 255, 0), new RgbColor(0, 0, 255),
            new Dictionary<DotaEventKind, RgbColor> { [kind] = color });
        var now = Stopwatch.GetTimestamp();
        var pulse = new[] { new DotaPulse(kind, now) };

        var colors = Enumerable.Range(0, 120)
            .Select(tick => DotaOverlay.Apply(new RgbColor[1], DeviceGeometry.Single("a"), settings, null, pulse, now + Seconds(tick * 0.05))[0])
            .ToList();

        Assert.Equal(RgbColor.Black, colors[0]);
        Assert.Contains(color, colors);
        Assert.Equal(RgbColor.Black, colors[^1]);

        AssertSmooth(colors);
    }

    [Fact]
    public void HealthBarFlowsToNewValue()
    {
        var settings = Settings(showBars: true);
        var geometry = DeviceGeometry.Strip("a", 10);
        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();
        var full = State(isAlive: true, isNight: false, isUltimateReady: false);

        feed.Update(full, now);
        feed.Update(full with { Health = 200 }, now + Seconds(1));

        var frames = Enumerable.Range(0, 30)
            .Select(tick => DotaOverlay.Apply(new RgbColor[10], geometry, settings, feed.Bars, Array.Empty<DotaPulse>(), now + Seconds(1 + tick * 0.05)))
            .ToList();

        // Полоска начинает с прежнего здоровья и доходит до нового, никогда не прибавляя по пути
        Assert.All(frames[0], c => Assert.Equal(settings.Health, c));
        Assert.Equal(2, frames[^1].Count(c => c == settings.Health));
        Assert.Equal(8, frames[^1].Count(c => c == RgbColor.Black));
        Assert.All(frames.Zip(frames.Skip(1)), pair => Assert.True(pair.Second.Sum(c => c.G) <= pair.First.Sum(c => c.G)));
        Assert.InRange(frames[4].Sum(c => c.G), 2 * 255 + 1, 10 * 255 - 1);
    }

    [Fact]
    public void DamageDoesNotHideUltimate()
    {
        var ultimate = new RgbColor(255, 200, 0);
        var settings = new DotaOverlaySettings(false, new RgbColor(0, 255, 0), new RgbColor(0, 0, 255),
            new Dictionary<DotaEventKind, RgbColor> { [DotaEventKind.Damage] = new RgbColor(255, 0, 0), [DotaEventKind.UltimateReady] = ultimate });
        var now = Stopwatch.GetTimestamp();
        var pulses = new[] { new DotaPulse(DotaEventKind.UltimateReady, now), new DotaPulse(DotaEventKind.Damage, now) };

        var frame = DotaOverlay.Apply(new RgbColor[1], DeviceGeometry.Single("a"), settings, null, pulses, now + Seconds(1));

        Assert.Equal(ultimate, frame[0]);
    }

    [Fact]
    public void UltimateDoesNotFlashAgainWhenManaHovers()
    {
        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();

        // Маны то хватает на ультимейт, то нет
        for (var i = 0; i < 6; i++)
            feed.Update(State(isAlive: true, isNight: false, isUltimateReady: i % 2 == 1), now + Seconds(i));

        Assert.Single(feed.Pulses, p => p.Kind == DotaEventKind.UltimateReady);
    }

    [Fact]
    public void RespawnDoesNotFlashUltimate()
    {
        var feed = new DotaFeed();
        var now = Stopwatch.GetTimestamp();

        feed.Update(State(isAlive: false, isNight: false, isUltimateReady: false), now);
        feed.Update(State(isAlive: true, isNight: false, isUltimateReady: true), now + Seconds(1));

        Assert.Empty(feed.Pulses);
    }

    [Fact]
    public void FeedAnnouncesMatchStartAndEnd()
    {
        var feed = new DotaFeed();
        var changes = new List<bool>();
        var now = Stopwatch.GetTimestamp();

        feed.MatchChanged += changes.Add;

        feed.Update(DotaGameState.None, now);
        feed.Update(State(isAlive: true, isNight: false, isUltimateReady: false), now + Seconds(1));
        feed.Update(State(isAlive: true, isNight: false, isUltimateReady: false), now + Seconds(2));
        feed.Update(DotaGameState.None, now + Seconds(3));

        Assert.Equal(new[] { true, false }, changes);
    }

    [Fact]
    public void SilentGameEndsMatch()
    {
        var feed = new DotaFeed();
        var changes = new List<bool>();
        var now = Stopwatch.GetTimestamp();

        feed.MatchChanged += changes.Add;
        feed.Update(State(isAlive: true, isNight: false, isUltimateReady: false), now);

        feed.Expire(now + Seconds(5));
        Assert.True(feed.State.IsInMatch);

        feed.Expire(now + Seconds(30));
        Assert.False(feed.State.IsInMatch);
        Assert.Equal(new[] { true, false }, changes);
    }

    [Fact]
    public void BarsFillStripByHealth()
    {
        var geometry = DeviceGeometry.Strip("a", 10);
        var settings = Settings(showBars: true);
        var state = State(isAlive: true, isNight: false, isUltimateReady: false) with { Health = 500, MaxHealth = 1000 };

        var now = Stopwatch.GetTimestamp();
        var frame = DotaOverlay.Apply(new RgbColor[10], geometry, settings, DotaBars.Next(null, state, now), Array.Empty<DotaPulse>(), now);

        Assert.Equal(settings.Health, frame[0]);
        Assert.Equal(settings.Health, frame[4]);
        Assert.Equal(RgbColor.Black, frame[5]);
        Assert.Equal(RgbColor.Black, frame[9]);
    }

    [Fact]
    public void PulseColorsFrameAndFadesOut()
    {
        var geometry = DeviceGeometry.Strip("a", 4);
        var settings = Settings(showBars: false);
        var now = Stopwatch.GetTimestamp();
        var pulse = new DotaPulse(DotaEventKind.Death, now);
        var original = new RgbColor[4];

        var atPeak = DotaOverlay.Apply(original, geometry, settings, null, new[] { pulse }, now + Seconds(1));
        var afterEnd = DotaOverlay.Apply(original, geometry, settings, null, new[] { pulse }, now + Seconds(10));

        Assert.All(atPeak, c => Assert.Equal(settings.Events[DotaEventKind.Death], c));
        Assert.All(original, c => Assert.Equal(RgbColor.Black, c));
        Assert.Same(original, afterEnd);
    }

    [Fact]
    public void DisabledEventDoesNotFlash()
    {
        var config = new DotaConfig { IsEnabled = true };

        config.EventOf(DotaEventKind.Death).IsEnabled = false;

        Assert.False(DotaOverlaySettings.From(config)!.Events.ContainsKey(DotaEventKind.Death));
        Assert.Null(DotaOverlaySettings.From(new DotaConfig()));
    }

    [Fact]
    public void NormalizeRestoresMissingEventsAndKeepsOwnColors()
    {
        var config = new DotaConfig
        {
            Events = new List<DotaEventConfig> { new(DotaEventKind.Night, "#112233"), new(DotaEventKind.Night, "#445566"), new(DotaEventKind.Day, "не цвет") },
            HealthColor = "тоже не цвет"
        };

        config.Normalize();

        Assert.Equal(5, config.Events.Count);
        Assert.Equal("#112233", config.EventOf(DotaEventKind.Night).Color);
        Assert.Equal("#FFB347", config.EventOf(DotaEventKind.Day).Color);
        Assert.Equal("#3DDC4E", config.HealthColor);
    }

    [Fact]
    public void ConfigFileMentionsListenerAddress()
    {
        var content = DotaGsiConfigFile.Content("secret");

        Assert.Contains(DotaGsiListener.Address, content);
        Assert.Contains("\"hero\"", content);
        Assert.Contains("\"token\" \"secret\"", content);
    }

    [Fact]
    public void StateWithoutTheRightTokenIsRejected()
    {
        const string withToken = """{ "auth": { "token": "secret" }, "map": { "game_state": "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS" } }""";

        Assert.True(DotaGsiParser.TryParse(withToken, "secret")!.IsInMatch);
        Assert.Null(DotaGsiParser.TryParse(withToken, "other"));
        Assert.Null(DotaGsiParser.TryParse(InMatch, "secret"));
        Assert.NotNull(DotaGsiParser.TryParse(InMatch));
    }

    [Fact]
    public void ConfigFileWithoutTokenIsNotCurrent()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lightspace-dota-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(Path.Combine(folder, "game", "dota"));

            Assert.False(DotaGsiConfigFile.IsCurrent(folder, "secret"));

            DotaGsiConfigFile.Install(folder, "secret");

            Assert.True(DotaGsiConfigFile.IsCurrent(folder, "secret"));
            Assert.False(DotaGsiConfigFile.IsCurrent(folder, "other"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ListenerAcceptsStateFromGame()
    {
        var feed = new DotaFeed();

        // Свободный порт, чтобы тест не зависел от запущенного приложения, которое держит порт игры
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);

        probe.Start();

        var port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;

        probe.Stop();

        var address = DotaGsiListener.AddressOf(port);

        using var listener = new DotaGsiListener(feed, port);

        listener.Start();
        Assert.Null(listener.Error);

        using var client = new HttpClient();
        using var response = await client.PostAsync(address, new StringContent(InMatch));

        Assert.True(response.IsSuccessStatusCode);
        Assert.True(feed.State.IsInMatch);
        Assert.Equal(600, feed.State.Health);
        Assert.True(feed.IsConnected);

        using var rejected = await client.GetAsync(address);

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    private static DotaGameState State(bool isAlive, bool isNight, bool isUltimateReady)
    {
        return new DotaGameState(true, true, isAlive, 1000, 1000, 300, 300, isNight, isUltimateReady);
    }

    private static DotaOverlaySettings Settings(bool showBars)
    {
        return new DotaOverlaySettings(showBars, new RgbColor(0, 255, 0), new RgbColor(0, 0, 255),
            new Dictionary<DotaEventKind, RgbColor> { [DotaEventKind.Death] = new RgbColor(255, 0, 0) });
    }

    /// <summary>
    /// Соседние кадры отличаются немного: цвет перетекает, а не вспыхивает.
    /// </summary>
    private static void AssertSmooth(IReadOnlyList<RgbColor> colors)
    {
        for (var i = 1; i < colors.Count; i++)
        {
            Assert.InRange(Math.Abs(colors[i].R - colors[i - 1].R), 0, 40);
            Assert.InRange(Math.Abs(colors[i].G - colors[i - 1].G), 0, 40);
        }
    }

    private static long Seconds(double seconds)
    {
        return (long)(seconds * Stopwatch.Frequency);
    }
}
