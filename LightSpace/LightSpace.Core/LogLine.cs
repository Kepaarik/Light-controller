namespace LightSpace.Core;

/// <summary>
/// Строка журнала.
/// </summary>
/// <param name="Sequence">Порядковый номер строки с запуска: по нему строки разных источников идут в порядке записи.</param>
/// <param name="Time">Когда строка записана.</param>
/// <param name="ThreadId">Поток, который её записал.</param>
/// <param name="SourceId">Чья это строка: приложения, поиска устройств или идентификатор устройства.</param>
/// <param name="SourceName">Название источника: «Приложение», «Поиск» или имя устройства.</param>
/// <param name="Message">Текст.</param>
public sealed record LogLine(long Sequence, DateTime Time, int ThreadId, string SourceId, string SourceName, string Message)
{
    /// <summary>
    /// Строка целиком, как в окне и в файле: «2026-11-30 14:05:01.123 [Поиск] [ 12] текст».
    /// </summary>
    public override string ToString()
    {
        return $"{Time:yyyy-MM-dd HH:mm:ss.fff} [{SourceName}] [{ThreadId,3}] {Message}";
    }
}
