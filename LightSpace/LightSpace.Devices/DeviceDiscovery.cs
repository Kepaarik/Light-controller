using LightSpace.Core;
using LightSpace.Devices.Ble;
using LightSpace.Devices.Govee;
using LightSpace.Devices.MagicHome;
using LightSpace.Devices.OpenRgb;
using LightSpace.Devices.Robobloq;
using LightSpace.Devices.RoyalKludge;
using LightSpace.Devices.Serial;
using LightSpace.Devices.Tuya;
using LightSpace.Devices.Wled;

namespace LightSpace.Devices;

/// <summary>
/// Одновременно ищет ленты всеми поддерживаемыми способами подключения.
/// </summary>
public sealed class DeviceDiscovery
{
    // Tuya рассылает анонсы раз в ~5 секунд, поэтому слушаем с запасом
    private static readonly TimeSpan ScanDuration = TimeSpan.FromSeconds(8);

    private readonly IDeviceDiscoverer[] _discoverers =
    {
        new BleDiscoverer(),
        new MagicHomeDiscoverer(),
        new GoveeDiscoverer(),
        new TuyaDiscoverer(),
        new SerialDiscoverer(),
        new RobobloqDiscoverer(),
        new RkKeyboardDiscoverer(),
        new WledDiscoverer(),
        new OpenRgbDiscoverer()
    };

    /// <summary>
    /// Найденные и уже открытые устройства; способ подключения, который не сработал, пишет ошибку в журнал.
    /// </summary>
    public async Task<IReadOnlyList<LedDevice>> DiscoverAllAsync(CancellationToken ct)
    {
        var results = await Task.WhenAll(_discoverers.Select(d => DiscoverSafeAsync(d, ct)));

        return results.SelectMany(r => r).ToList();
    }

    /// <summary>
    /// Ошибка одного способа подключения (например, выключенный Bluetooth) не должна мешать остальным.
    /// </summary>
    private static async Task<IReadOnlyList<LedDevice>> DiscoverSafeAsync(IDeviceDiscoverer discoverer, CancellationToken ct)
    {
        try
        {
            return await discoverer.DiscoverAsync(ScanDuration, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            DeviceLog.WriteSearch($"{discoverer.Protocol}: поиск не удался: {e.Message}");

            return Array.Empty<LedDevice>();
        }
    }
}
