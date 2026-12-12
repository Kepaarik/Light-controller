using System.Diagnostics;
using System.Net;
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

    private static readonly TimeSpan ExpireInterval = TimeSpan.FromSeconds(1);

    private readonly DotaFeed _feed;
    private readonly int _port;
    private readonly object _lock = new();

    private HttpListener? _listener;
    private Timer? _expireTimer;

    /// <param name="feed">Куда передавать принятое состояние.</param>
    /// <param name="port">Порт приёма; игра шлёт на <see cref="Port"/>, другой нужен только там, где он может быть занят.</param>
    public DotaGsiListener(DotaFeed feed, int port = Port)
    {
        _feed = feed;
        _port = port;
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

            var listener = new HttpListener();

            listener.Prefixes.Add(AddressOf(_port));

            try
            {
                listener.Start();
            }
            catch (HttpListenerException e)
            {
                // Порт занят другой программой или запрещён системой: игра в этом случае ничего не передаст
                Error = $"Не удалось занять порт {_port}: {e.Message}";
                listener.Close();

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
        HttpListener? listener;

        lock (_lock)
        {
            listener = _listener;
            _listener = null;

            _expireTimer?.Dispose();
            _expireTimer = null;
        }

        if (listener == null)
            return;

        listener.Close();
        _feed.Reset();
    }

    public void Dispose()
    {
        Stop();
    }

    private async Task AcceptLoopAsync(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                // Приёмник остановили
                return;
            }

            try
            {
                await HandleAsync(context);
            }
            catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException)
            {
                // Игра оборвала соединение на полуслове: следующее состояние придёт через пару секунд
                Trace.TraceWarning($"Light Space: не удалось принять состояние Dota 2: {e.Message}");
            }
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        var request = context.Request;
        var response = context.Response;

        try
        {
            if (request.HttpMethod != "POST" || request.ContentLength64 > MaxBodySize)
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                return;
            }

            using var reader = new StreamReader(request.InputStream, Encoding.UTF8);

            var body = await reader.ReadToEndAsync();

            if (DotaGsiParser.TryParse(body) is { } state)
                _feed.Update(state, Stopwatch.GetTimestamp());

            response.StatusCode = (int)HttpStatusCode.OK;
        }
        finally
        {
            response.Close();
        }
    }
}
