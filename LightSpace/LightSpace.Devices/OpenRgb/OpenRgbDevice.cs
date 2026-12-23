using System.Net;
using LightSpace.Core;

namespace LightSpace.Devices.OpenRgb;

/// <summary>
/// Контроллер подсветки, которым управляет запущенный OpenRGB: материнская плата, память, видеокарта, мышь и другие.
/// У каждого контроллера своё соединение с сервером; оборванное открывается заново при следующей команде.
/// </summary>
public sealed class OpenRgbDevice : LedDevice, IAddressableLedDevice
{
    private readonly IPEndPoint _server;
    private readonly OpenRgbController _controller;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private OpenRgbClient? _client;

    // Номер контроллера на сервере; уточняется при каждом подключении
    private int _index;

    public OpenRgbDevice(IPEndPoint server, OpenRgbController controller)
    {
        _server = server;
        _controller = controller;
        _index = controller.Index;
    }

    /// <summary>
    /// Номер контроллера на сервере меняется при перезапуске OpenRGB, поэтому устройство узнаётся по названию и месту.
    /// </summary>
    public override string Id => IdOf(_controller);

    public override string Name => _controller.Name;

    public override string Protocol => _controller.Vendor.Length > 0 ? $"OpenRGB · {_controller.Vendor}" : "OpenRGB";

    public override string Address => $"{_server} #{_index}";

    public int LedCount => _controller.LedCount;

    /// <summary>
    /// Подсветку на платах и памяти OpenRGB выключает только чёрным цветом.
    /// </summary>
    public override Task SetPowerAsync(bool isOn, CancellationToken ct = default)
    {
        return isOn ? Task.CompletedTask : SetColorAsync(new RgbColor(0, 0, 0), 0, ct);
    }

    public override Task SetColorAsync(RgbColor color, int brightness, CancellationToken ct = default)
    {
        return SetLedColorsAsync(Enumerable.Repeat(color, LedCount).ToArray(), brightness, ct);
    }

    public async Task SetLedColorsAsync(IReadOnlyList<RgbColor> colors, int brightness, CancellationToken ct = default)
    {
        var scaled = new RgbColor[LedCount];

        for (var i = 0; i < scaled.Length; i++)
            scaled[i] = (i < colors.Count ? colors[i] : new RgbColor(0, 0, 0)).Scale(brightness);

        await _lock.WaitAsync(ct);
        try
        {
            try
            {
                await SendLedsAsync(scaled, ct);
            }
            catch (Exception e) when (e is IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
            {
                // OpenRGB могли перезапустить — подключаемся заново один раз
                CloseClient();
                await SendLedsAsync(scaled, ct);
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    public override void Dispose()
    {
        CloseClient();
        _lock.Dispose();
    }

    private async Task SendLedsAsync(RgbColor[] colors, CancellationToken ct)
    {
        _client ??= await ConnectAsync(ct);

        await _client.SendAsync((uint)_index, OpenRgbProtocol.UpdateLeds, OpenRgbProtocol.UpdateLedsData(colors), ct);
    }

    private async Task<OpenRgbClient> ConnectAsync(CancellationToken ct)
    {
        var client = await OpenRgbClient.ConnectAsync(_server, ct);

        try
        {
            // После перезапуска OpenRGB под прежним номером может стоять другой контроллер
            var controllers = await client.ListControllersAsync(ct);
            var own = controllers.FirstOrDefault(c => IdOf(c) == Id) ?? throw new IOException($"OpenRGB не видит «{Name}»");

            _index = own.Index;

            // Свой режим нужен, чтобы контроллер показывал присланные цвета, а не свой эффект
            await client.SendAsync((uint)_index, OpenRgbProtocol.SetCustomMode, ReadOnlyMemory<byte>.Empty, ct);

            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static string IdOf(OpenRgbController controller)
    {
        return $"openrgb:{controller.Name}:{(controller.Serial.Length > 0 ? controller.Serial : controller.Location)}";
    }

    private void CloseClient()
    {
        _client?.Dispose();
        _client = null;
    }
}
