namespace LightSpace.Core;

/// <summary>
/// Строка журнала.
/// </summary>
/// <param name="Sequence">Порядковый номер строки с запуска: по нему строки разных разделов идут в порядке записи.</param>
/// <param name="Time">Когда строка записана.</param>
/// <param name="ThreadId">Поток, который её записал.</param>
/// <param name="Category">Раздел журнала.</param>
/// <param name="Message">Текст.</param>
public sealed record LogLine(long Sequence, DateTime Time, int ThreadId, LogCategory Category, string Message)
{
    /// <summary>
    /// Название раздела в тексте журнала.
    /// </summary>
    public static string CategoryName(LogCategory category) => category switch
    {
        LogCategory.App => "Приложение",
        LogCategory.Devices => "Устройства",
        LogCategory.Commands => "Команды",
        _ => category.ToString()
    };

    /// <summary>
    /// Строка целиком, как в окне и в файле: «2026-11-30 14:05:01.123 Устройства [ 12] текст».
    /// </summary>
    public override string ToString()
    {
        return $"{Time:yyyy-MM-dd HH:mm:ss.fff} {CategoryName(Category),-10} [{ThreadId,3}] {Message}";
    }
}
