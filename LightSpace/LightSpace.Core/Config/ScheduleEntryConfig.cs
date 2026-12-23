using System.Globalization;

namespace LightSpace.Core.Config;

/// <summary>
/// Действие по расписанию: каждый день в это время включить пресет или выключить подсветку.
/// </summary>
public sealed class ScheduleEntryConfig
{
    private const string TimeFormat = "HH:mm";

    /// <summary>
    /// Время суток в виде «21:00».
    /// </summary>
    public string Time { get; set; } = "21:00";

    /// <summary>
    /// Пресет, который включается в это время; null — подсветка выключается.
    /// </summary>
    public string? ProfileId { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Читает время суток из текста, например «21:00», «9:30» или «9.30».
    /// </summary>
    /// <returns>true — в тексте время; тогда оно записано в time.</returns>
    public static bool TryParseTime(string? text, out TimeOnly time)
    {
        var clean = text?.Trim().Replace('.', ':');

        return TimeOnly.TryParseExact(clean, new[] { TimeFormat, "H:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>
    /// Время суток в виде, в котором оно хранится в настройках.
    /// </summary>
    public static string FormatTime(TimeOnly time)
    {
        return time.ToString(TimeFormat, CultureInfo.InvariantCulture);
    }
}
