namespace LightSpace.Core.Config;

/// <summary>
/// Событие матча Dota 2, на которое подсветка откликается цветом.
/// </summary>
public enum DotaEventKind
{
    /// <summary>Герой игрока погиб.</summary>
    Death,

    /// <summary>Ультимейт героя снова можно использовать.</summary>
    UltimateReady,

    /// <summary>В игре наступила ночь.</summary>
    Night,

    /// <summary>В игре наступил день.</summary>
    Day,

    /// <summary>Герой получил урон и остался жив. Мигают только устройства одного цвета: у остальных здоровье видно на полоске.</summary>
    Damage
}

/// <summary>
/// Настройка одного события матча: откликается ли подсветка и каким цветом.
/// </summary>
public sealed class DotaEventConfig
{
    public DotaEventConfig()
    {
    }

    public DotaEventConfig(DotaEventKind kind, string color)
    {
        Kind = kind;
        Color = color;
    }

    /// <summary>
    /// Событие, которое настраивается.
    /// </summary>
    public DotaEventKind Kind { get; set; }

    /// <summary>
    /// Подсветка откликается на это событие.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Цвет события в формате #RRGGBB.
    /// </summary>
    public string Color { get; set; } = "#FFFFFF";
}

/// <summary>
/// Синхронизация подсветки с матчем Dota 2: что показывать из состояния игры и какой профиль включать на время матча.
/// </summary>
public sealed class DotaConfig
{
    /// <summary>
    /// Приложение принимает состояние игры от Dota 2.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Папка игры (внутри неё лежит папка game); пусто — игра ещё не найдена. Туда записывается файл интеграции.
    /// </summary>
    public string GameFolder { get; set; } = "";

    /// <summary>
    /// Секрет установки: он записывается в файл интеграции, и приёмник принимает только состояние с этим секретом.
    /// Свой у каждой установки приложения; в файлах без него появляется новый.
    /// </summary>
    public string Token { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>
    /// Показывать здоровье и ману героя полосками на клавиатуре и лентах.
    /// </summary>
    public bool ShowBars { get; set; } = true;

    /// <summary>
    /// Цвет полоски здоровья в формате #RRGGBB.
    /// </summary>
    public string HealthColor { get; set; } = "#3DDC4E";

    /// <summary>
    /// Цвет полоски маны в формате #RRGGBB.
    /// </summary>
    public string ManaColor { get; set; } = "#2F7BFF";

    /// <summary>
    /// События матча, на которые подсветка откликается: по одной записи на событие.
    /// </summary>
    public List<DotaEventConfig> Events { get; set; } = DefaultEvents();

    /// <summary>
    /// Включать профиль на время матча.
    /// </summary>
    public bool IsProfileSwitchEnabled { get; set; }

    /// <summary>
    /// Профиль, который включается с началом матча; null — профиль не выбран.
    /// </summary>
    public string? ProfileId { get; set; }

    /// <summary>
    /// После матча вернуть подсветку, которая играла до него.
    /// </summary>
    public bool RestoreAfterMatch { get; set; } = true;

    /// <summary>
    /// Настройка события; у каждого события она есть всегда.
    /// </summary>
    public DotaEventConfig EventOf(DotaEventKind kind)
    {
        return Events.First(e => e.Kind == kind);
    }

    /// <summary>
    /// Приводит значения к допустимым: файл могли поправить руками.
    /// </summary>
    public void Normalize()
    {
        GameFolder ??= "";

        if (string.IsNullOrWhiteSpace(Token))
            Token = Guid.NewGuid().ToString("N");

        if (!RgbColor.TryParse(HealthColor, out _))
            HealthColor = "#3DDC4E";

        if (!RgbColor.TryParse(ManaColor, out _))
            ManaColor = "#2F7BFF";

        // У каждого события ровно одна запись, а в файле их могло быть больше, меньше или вовсе не быть
        var saved = (Events ?? new List<DotaEventConfig>()).Where(e => e != null && Enum.IsDefined(e.Kind));

        Events = DefaultEvents();

        foreach (var defaults in Events)
        {
            var own = saved.FirstOrDefault(e => e.Kind == defaults.Kind);

            if (own == null)
                continue;

            defaults.IsEnabled = own.IsEnabled;
            defaults.Color = RgbColor.TryParse(own.Color, out _) ? own.Color : defaults.Color;
        }
    }

    private static List<DotaEventConfig> DefaultEvents()
    {
        return new List<DotaEventConfig>
        {
            new(DotaEventKind.Death, "#FF2A2A"),
            new(DotaEventKind.UltimateReady, "#FFC21A"),
            new(DotaEventKind.Night, "#3A4BFF"),
            new(DotaEventKind.Day, "#FFB347"),
            new(DotaEventKind.Damage, "#FF2A2A")
        };
    }
}
