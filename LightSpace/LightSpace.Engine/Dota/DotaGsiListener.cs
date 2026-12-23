using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Принимает состояние матча, которое Dota 2 сама присылает на локальный адрес приложения, и передаёт его в <see cref="DotaFeed"/>.
/// Слушает только этот компьютер.
/// </summary>
public sealed class DotaGsiListener : IDisposable
{
    /// <summary>
    /// Порт, на который игра шлёт состояние; он же записывается в файл интеграции.
    /// </summary>
    public const int Port = 38155;

    // Состояние матча — несколько килобайт; всё, что больше, прислала не игра
    private const long MaxBodySize = 1024 * 1024;

    // Заголовки запроса игры — сотни байт
    private const int MaxHeaderSize = 16 * 1024;

    private static readonly TimeSpan ExpireInterval = TimeSpan.FromSeconds(1);

    // Игра шлёт запрос целиком и сразу; кто молчит дольше, тот не игра
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

    private readonly DotaFeed _feed;
    private readonly int _port;
    private readonly string _token;
    private readonly object _lock = new();

    private TcpListener? _listener;
    private Timer? _expireTimer;

    /// <param name="feed">Куда передавать принятое состояние.</param>
    /// <param name="port">Порт приёма; игра шлёт на <see cref="Port"/>, другой нужен только там, где он может быть занят.</param>
    /// <param name="token">Секрет из файла интеграции: состояние без него не принимается; пусто — секрет не проверяется.</param>
    public DotaGsiListener(DotaFeed feed, int port = Port, string token = "")
    {
        _feed = feed;
        _port = port;
        _token = token;
    }

    /// <summary>
    /// Адрес, на который игра шлёт состояние.
    /// </summary>
    public static string Address => AddressOf(Port);

    /// <summary>
    /// Адрес приёма на заданном порту.
    /// </summary>
    public static string AddressOf(int port) => $"http://127.0.0.1:{port}/";

    /// <summary>
    /// Приёмник запущен и ждёт игру.
    /// </summary>
    public bool IsListening
    {
        get
        {
            lock (_lock)
                return _listener != null;
        }
    }

    /// <summary>
    /// Почему приёмник не запустился; null — ошибок нет.
    /// </summary>
    public string? Error { get; private set; }

    /// <summary>
    /// Запускает приём состояния; уже запущенный приёмник остаётся как есть.
    /// </summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_listener != null)
                return;

            var listener = new TcpListener(IPAddress.Loopback, _port);

            try
            {
                listener.Start();
            }
            catch (SocketException e)
            {
                // Порт занят другой программой или запрещён системой: игра в этом случае ничего не передаст
                Error = $"Не удалось занять порт {_port}: {e.Message}";

                return;
            }

            Error = null;
            _listener = listener;
            _expireTimer = new Timer(_ => _feed.Expire(Stopwatch.GetTimestamp()), null, ExpireInterval, ExpireInterval);

            _ = Task.Run(() => AcceptLoopAsync(listener));
        }
    }

    /// <summary>
    /// Останавливает приём и забывает матч.
    /// </summary>
    public void Stop()
    {
        TcpListener? listener;

        lock (_lock)
        {
            listener = _listener;
            _listener = null;
            Error = null;

            _expireTimer?.Dispose();
            _expireTimer = null;
        }

        if (listener == null)
            return;

        listener.Stop();
        _feed.Reset();
    }

    public void Dispose()
    {
        Stop();
    }

    private async Task AcceptLoopAsync(TcpListener listener)
    {
        while (true)
        {
            TcpClient client;

            try
            {
                client = await listener.AcceptTcpClientAsync();
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                // Приёмник остановили
                return;
            }

            _ = Task.Run(() => HandleAsync(listener, client));
        }
    }

    private async Task HandleAsync(TcpListener listener, TcpClient client)
    {
        using (client)
        {
            using var timeout = new CancellationTokenSource(RequestTimeout);

            try
            {
                var stream = client.GetStream();
                var request = await ReadRequestAsync(stream, timeout.Token);

                if (request is { Method: "POST", Body: { } body })
                {
                    if (DotaGsiParser.TryParse(body, _token) is { } state)
                    {
                        // Запрос, который дочитали уже после остановки приёма, не должен вернуть забытый матч
                        lock (_lock)
                        {
                            if (_listener == listener)
                                _feed.Update(state, Stopwatch.GetTimestamp());
                        }
                    }

                    await RespondAsync(stream, "200 OK", timeout.Token);
                }
                else
                {
                    await RespondAsync(stream, "400 Bad Request", timeout.Token);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
            {
                // Игра оборвала соединение на полуслове: следующее состояние придёт через пару секунд
                Trace.TraceWarning($"Light Space: не удалось принять состояние Dota 2: {e.Message}");
            }
        }
    }

    /// <summary>
    /// Читает запрос: метод и тело. Тело null — оно слишком большое или запрос не разобрать; сам запрос null — соединение закрыли раньше времени.
    /// </summary>
    private static async Task<(string Method, string? Body)?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var data = new MemoryStream();
        var chunk = new byte[8192];
        var headerEnd = -1;

        while (headerEnd < 0)
        {
            var read = await stream.ReadAsync(chunk, ct);

            if (read == 0)
                return null;

            data.Write(chunk, 0, read);

            headerEnd = new ReadOnlySpan<byte>(data.GetBuffer(), 0, (int)data.Length).IndexOf("\r\n\r\n"u8);

            if (headerEnd < 0 && data.Length > MaxHeaderSize)
                return ("", null);
        }

        var lines = Encoding.ASCII.GetString(data.GetBuffer(), 0, headerEnd).Split("\r\n");
        var method = lines[0].Split(' ')[0];
        var length = 0L;

        foreach (var line in lines.Skip(1))
        {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) && !long.TryParse(line["Content-Length:".Length..].Trim(), out length))
                return (method, null);
        }

        if (method != "POST" || length < 0 || length > MaxBodySize)
            return (method, null);

        var bodyStart = headerEnd + 4;

        while (data.Length - bodyStart < length)
        {
            var read = await stream.ReadAsync(chunk, ct);

            if (read == 0)
                return null;

            data.Write(chunk, 0, read);
        }

        return (method, Encoding.UTF8.GetString(data.GetBuffer(), bodyStart, (int)length));
    }

    private static async Task RespondAsync(NetworkStream stream, string status, CancellationToken ct)
    {
        var response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");

        await stream.WriteAsync(response, ct);
    }
}
