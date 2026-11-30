using System.Diagnostics;
using System.IO;
using LightSpace.Core;

namespace LightSpace.App.Services;

/// <summary>
/// Файл журнала %AppData%\LightSpace\log.txt: все строки журнала — приложения, поиска и каждого устройства — с датой,
/// временем и источником. Сообщения, которые пишутся через Trace, попадают в журнал приложения.
/// Файл больше 20 МБ уходит в log.old.txt, и запись начинается заново — при запуске и во время работы.
/// </summary>
public static class FileLog
{
    // Команды идут с каждым кадром: без ограничения файл вырос бы на десятки мегабайт за час
    private const long MaxSize = 20 * 1024 * 1024;

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LightSpace");

    private static readonly string FilePath = Path.Combine(Folder, "log.txt");
    private static readonly string OldFilePath = Path.Combine(Folder, "log.old.txt");

    private static readonly object Sync = new();

    private static StreamWriter? _writer;

    /// <summary>
    /// Начинает писать журнал в файл. Если файл открыть не удалось, журнал остаётся только в окне.
    /// </summary>
    public static void Start()
    {
        Trace.Listeners.Add(new LogTraceListener());
        Trace.AutoFlush = true;

        lock (Sync)
            _writer = Open();

        DeviceLog.Written += OnWritten;

        Trace.WriteLine($"Light Space {UpdateCheck.Current}: запуск");
    }

    /// <summary>
    /// Дописывает в файл всё, что ещё в буфере, и закрывает его.
    /// </summary>
    public static void Stop()
    {
        DeviceLog.Written -= OnWritten;

        lock (Sync)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }

    private static void OnWritten(LogLine line)
    {
        lock (Sync)
        {
            if (_writer is null)
                return;

            try
            {
                _writer.WriteLine(line);

                // Строки устройств идут потоком с каждым кадром и сбрасываются на диск вместе с буфером; строки приложения
                // и поиска редкие и важные — например, необработанная ошибка перед падением, — их сразу на диск
                if (line.SourceId is DeviceLog.AppSourceId or DeviceLog.SearchSourceId)
                    _writer.Flush();

                if (_writer.BaseStream.Length > MaxSize)
                {
                    _writer.Dispose();
                    _writer = Open();
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // Диск недоступен — журнал остаётся в окне
            }
        }
    }

    /// <summary>
    /// Открывает файл журнала на дозапись; большой файл перед этим уходит в log.old.txt. null — открыть не удалось.
    /// </summary>
    private static StreamWriter? Open()
    {
        try
        {
            Directory.CreateDirectory(Folder);

            var file = new FileInfo(FilePath);

            if (file.Exists && file.Length > MaxSize)
                File.Move(FilePath, OldFilePath, overwrite: true);

            // Второй запущенный экземпляр тоже может писать в тот же файл
            var stream = new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

            return new StreamWriter(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Без файла журнала приложение работает так же
            return null;
        }
    }

    /// <summary>
    /// Передаёт сообщения Trace в журнал приложения.
    /// </summary>
    public sealed class LogTraceListener : TraceListener
    {
        // Начало строки, записанное через Write без перевода строки
        private string _pending = "";

        public override void Write(string? message)
        {
            _pending += message;
        }

        public override void WriteLine(string? message)
        {
            DeviceLog.WriteApp(_pending + message);
            _pending = "";
        }

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id,
            string? message)
        {
            DeviceLog.WriteApp(Describe(eventType, message));
        }

        public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id,
            string? format, params object?[]? args)
        {
            var message = args is { Length: > 0 } && format is not null ? string.Format(format, args) : format;

            DeviceLog.WriteApp(Describe(eventType, message));
        }

        /// <summary>
        /// Предупреждения и ошибки помечены, чтобы их было видно среди остальных строк.
        /// </summary>
        private static string Describe(TraceEventType eventType, string? message)
        {
            return eventType switch
            {
                TraceEventType.Critical or TraceEventType.Error => $"ошибка: {message}",
                TraceEventType.Warning => $"предупреждение: {message}",
                _ => message ?? ""
            };
        }
    }
}
