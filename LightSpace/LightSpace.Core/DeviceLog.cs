using System.Text;

namespace LightSpace.Core;

/// <summary>
/// Журнал приложения и устройств для разбора неполадок: что нашлось при поиске, какие команды ушли
/// на устройство и чем они закончились, а также сообщения самого приложения. Пишет всегда; последние строки
/// каждого раздела держит в памяти для окна, и все строки уходят подписчикам <see cref="Written"/> (файл журнала).
/// </summary>
public static class DeviceLog
{
    // Сколько последних строк каждого раздела держать в памяти: команды идут с каждым кадром и не должны
    // вытеснять из окна редкие строки поиска и подключения. Полный журнал — в файле
    private const int MaxLinesPerCategory = 1000;

    private static readonly object Sync = new();

    private static readonly Dictionary<LogCategory, LinkedList<LogLine>> Lines =
        Enum.GetValues<LogCategory>().ToDictionary(category => category, _ => new LinkedList<LogLine>());

    private static long _sequence;

    /// <summary>
    /// В журнал добавилась строка или он очищен. Вызывается из любого потока.
    /// </summary>
    public static event EventHandler? Changed;

    /// <summary>
    /// В журнал добавилась строка. Вызывается из потока, который её записал.
    /// </summary>
    public static event Action<LogLine>? Written;

    /// <summary>
    /// Добавляет строку в раздел «Устройства».
    /// </summary>
    public static void Write(string message) => Write(LogCategory.Devices, message);

    /// <summary>
    /// Добавляет строку о команде, ушедшей на устройство, в раздел «Команды».
    /// </summary>
    public static void WriteCommand(string message) => Write(LogCategory.Commands, message);

    /// <summary>
    /// Добавляет строку в раздел <paramref name="category"/>.
    /// </summary>
    public static void Write(LogCategory category, string message)
    {
        var line = new LogLine(Interlocked.Increment(ref _sequence), DateTime.Now, Environment.CurrentManagedThreadId,
            category, message);

        lock (Sync)
        {
            var lines = Lines[category];

            lines.AddLast(line);

            if (lines.Count > MaxLinesPerCategory)
                lines.RemoveFirst();
        }

        Written?.Invoke(line);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Байты команды в шестнадцатеричном виде: «7E 00 05 …».
    /// </summary>
    public static string Hex(IReadOnlyList<byte> data)
    {
        var builder = new StringBuilder(data.Count * 3);

        foreach (var b in data)
        {
            if (builder.Length > 0)
                builder.Append(' ');

            builder.Append(b.ToString("X2"));
        }

        return builder.ToString();
    }

    /// <summary>
    /// Строки из памяти одним текстом: раздела <paramref name="category"/> или, если он не указан, всех разделов
    /// в порядке записи.
    /// </summary>
    public static string GetText(LogCategory? category)
    {
        List<LogLine> lines;

        lock (Sync)
        {
            lines = category is { } only
                ? Lines[only].ToList()
                : Lines.Values.SelectMany(list => list).OrderBy(line => line.Sequence).ToList();
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Очищает строки в памяти; файл журнала не меняется.
    /// </summary>
    public static void Clear()
    {
        lock (Sync)
        {
            foreach (var lines in Lines.Values)
                lines.Clear();
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }
}
