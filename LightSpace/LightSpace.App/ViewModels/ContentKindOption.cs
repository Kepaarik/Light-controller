namespace LightSpace.App.ViewModels;

/// <summary>
/// Тип содержимого устройства в сегментах: эффект, экран, музыка, встроенный эффект.
/// </summary>
/// <param name="Title">Название типа на сегменте.</param>
public sealed record ContentKindOption(string Title)
{
    /// <summary>
    /// Эффект из галереи.
    /// </summary>
    public static readonly ContentKindOption Effect = new("Эффект") { TabTitle = "Мои" };

    /// <summary>
    /// Цвета краёв монитора, за которым висит лента.
    /// </summary>
    public static readonly ContentKindOption Screen = new("Экран");

    /// <summary>
    /// Свет, который следует за звуком компьютера или микрофона.
    /// </summary>
    public static readonly ContentKindOption Music = new("Музыка");

    /// <summary>
    /// Эффекты, которые устройства играют сами, без кадров от приложения.
    /// </summary>
    public static readonly ContentKindOption Builtin = new("Встроенный") { TabTitle = "Контроллер" };

    /// <summary>
    /// Название типа на вкладке эффектов устройства; если не задано — то же, что на сегменте.
    /// </summary>
    public string TabTitle
    {
        get => _tabTitle ?? Title;
        init => _tabTitle = value;
    }

    private readonly string? _tabTitle;

    public override string ToString() => Title;
}
