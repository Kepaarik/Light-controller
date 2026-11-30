using System.Text;

namespace LightSpace.Core;

/// <summary>
/// Журнал приложения и устройств для разбора неполадок: сообщения приложения, поиск устройств и всё, что происходит
/// с каждым устройством, включая каждую ушедшую на него команду. Пишет всегда; последние строки каждого источника
/// держит в памяти для окна, и все строки уходят подписчикам <see cref="Written"/> (файл журнала).
/// </summary>
public static class DeviceLog
{
    /// <summary>
    /// Источник строк самого приложения: запуск, выход, ошибки захвата, обновления.
    /// </summary>
    public const string AppSourceId = "app";

    /// <summary>
    /// Источник строк поиска устройств.
    /// </summary>
    public const string SearchSourceId = "search";

    // Сколько последних строк каждого источника держать в памяти. Полный журнал — в файле
    private const int MaxLinesPerSource = 2000;

    private static readonly object Sync = new();

    // Источники в порядке появления: приложение и поиск всегда первыми, устройства — по мере первых строк
    private static readonly List<LogSource> Sources = new()
    {
        new LogSource(AppSourceId, "Приложение"),
        new LogSource(SearchSourceId, "Поиск")
    };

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
    /// Добавляет строку приложения.
    /// </summary>
    public static void WriteApp(string message) => Write(AppSourceId, null, message);

    /// <summary>
    /// Добавляет строку поиска устройств.
    /// </summary>
    public static void WriteSearch(string message) => Write(SearchSourceId, null, message);

    /// <summary>
    /// Добавляет строку устройства <paramref name="deviceId"/>; у его строк в журнале название <paramref name="deviceName"/>.
    /// </summary>
    public static void WriteDevice(string deviceId, string deviceName, string message) => Write(deviceId, deviceName, message);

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
    /// Источники строк в порядке появления: идентификатор и название.
    /// </summary>
    public static IReadOnlyList<(string Id, string Name)> GetSources()
    {
        lock (Sync)
            return Sources.Select(source => (source.Id, source.Name)).ToList();
    }

    /// <summary>
    /// Строки источника <paramref name="sourceId"/> из памяти одним текстом.
    /// </summary>
    public static string GetText(string sourceId)
    {
        List<LogLine> lines;

        lock (Sync)
            lines = Sources.FirstOrDefault(source => source.Id == sourceId)?.Lines.ToList() ?? new List<LogLine>();

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Очищает строки в памяти; файл журнала не меняется.
    /// </summary>
    public static void Clear()
    {
        lock (Sync)
        {
            foreach (var source in Sources)
                source.Lines.Clear();
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Добавляет строку источника; name — новое название источника, null — оставить прежнее.
    /// </summary>
    private static void Write(string sourceId, string? name, string message)
    {
        LogLine line;

        lock (Sync)
        {
            var source = Sources.FirstOrDefault(s => s.Id == sourceId);

            if (source is null)
            {
                source = new LogSource(sourceId, name ?? sourceId);
                Sources.Add(source);
            }
            else if (name is not null)
            {
                // Устройство могло получить другое имя, например после чтения параметров
                source.Name = name;
            }

            line = new LogLine(++_sequence, DateTime.Now, Environment.CurrentManagedThreadId, source.Id, source.Name, message);

            source.Lines.AddLast(line);

            if (source.Lines.Count > MaxLinesPerSource)
                source.Lines.RemoveFirst();
        }

        Written?.Invoke(line);
        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// Источник строк журнала и его последние строки.
    /// </summary>
    private sealed class LogSource
    {
        public LogSource(string id, string name)
        {
            Id = id;
            Name = name;
        }

        public string Id { get; }

        public string Name { get; set; }

        public LinkedList<LogLine> Lines { get; } = new();
    }
}
