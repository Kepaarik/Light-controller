using System.Text.Json;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Состояние матча Dota 2 в один момент: то, что нужно подсветке.
/// </summary>
/// <param name="IsInMatch">Идёт матч: подготовка к бою или бой.</param>
/// <param name="HasHero">Игрок играет героем: в меню и у наблюдателя героя нет.</param>
/// <param name="IsAlive">Герой жив.</param>
/// <param name="IsNight">В игре ночь.</param>
/// <param name="IsUltimateReady">Ультимейт героя можно использовать.</param>
public sealed record DotaGameState(bool IsInMatch, bool HasHero, bool IsAlive, int Health, int MaxHealth, int Mana, int MaxMana,
    bool IsNight, bool IsUltimateReady)
{
    /// <summary>
    /// Состояние без матча.
    /// </summary>
    public static readonly DotaGameState None = new(false, false, false, 0, 0, 0, 0, false, false);

    /// <summary>
    /// Доля здоровья героя, от 0 до 1.
    /// </summary>
    public double HealthFraction => MaxHealth > 0 ? Math.Clamp((double)Health / MaxHealth, 0, 1) : 0;

    /// <summary>
    /// Доля маны героя, от 0 до 1.
    /// </summary>
    public double ManaFraction => MaxMana > 0 ? Math.Clamp((double)Mana / MaxMana, 0, 1) : 0;
}

/// <summary>
/// Читает то, что Dota 2 присылает о матче (Game State Integration).
/// </summary>
public static class DotaGsiParser
{
    // Состояния игры, в которых герой уже выбран и матч идёт
    private const string PreGame = "PRE_GAME";
    private const string InProgress = "GAME_IN_PROGRESS";

    /// <summary>
    /// Состояние из присланного JSON; null — это не JSON, не то, что присылает игра, или в нём нет секрета token.
    /// Пустой token — секрет не проверяется.
    /// </summary>
    public static DotaGameState? TryParse(string json, string token = "")
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
                return null;

            if (token != "" && !HasToken(root, token))
                return null;

            var isInMatch = false;
            var isNight = false;

            if (root.TryGetProperty("map", out var map) && map.ValueKind == JsonValueKind.Object)
            {
                var state = map.TryGetProperty("game_state", out var gameState) && gameState.ValueKind == JsonValueKind.String
                    ? gameState.GetString() ?? ""
                    : "";

                isInMatch = state.EndsWith(PreGame, StringComparison.Ordinal) || state.EndsWith(InProgress, StringComparison.Ordinal);

                // Ночь наступает по часам игры, а ультимейт Night Stalker делает ночь днём
                isNight = Bool(map, "nightstalker_night") || (map.TryGetProperty("daytime", out _) && !Bool(map, "daytime"));
            }

            if (!root.TryGetProperty("hero", out var hero) || hero.ValueKind != JsonValueKind.Object || Number(hero, "max_health") <= 0)
                return DotaGameState.None with { IsInMatch = isInMatch, IsNight = isNight };

            return new DotaGameState(isInMatch, true, Bool(hero, "alive"), Number(hero, "health"), Number(hero, "max_health"),
                Number(hero, "mana"), Number(hero, "max_mana"), isNight, IsUltimateReady(root));
        }
        catch (JsonException)
        {
            // Игра прислала не то, что обещала в файле интеграции — такое состояние пропускается
            return null;
        }
    }

    /// <summary>
    /// Игра прислала секрет из файла интеграции: раздел auth с полем token.
    /// </summary>
    private static bool HasToken(JsonElement root, string token)
    {
        return root.TryGetProperty("auth", out var auth) && auth.ValueKind == JsonValueKind.Object
            && auth.TryGetProperty("token", out var sent) && sent.ValueKind == JsonValueKind.String
            && sent.GetString() == token;
    }

    /// <summary>
    /// Ультимейт героя изучен, не на перезарядке и хватает маны.
    /// </summary>
    private static bool IsUltimateReady(JsonElement root)
    {
        if (!root.TryGetProperty("abilities", out var abilities) || abilities.ValueKind != JsonValueKind.Object)
            return false;

        foreach (var property in abilities.EnumerateObject())
        {
            var ability = property.Value;

            if (ability.ValueKind == JsonValueKind.Object && Bool(ability, "ultimate"))
                return Number(ability, "level") > 0 && Number(ability, "cooldown") == 0 && Bool(ability, "can_cast");
        }

        return false;
    }

    private static bool Bool(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }

    private static int Number(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
    }
}
