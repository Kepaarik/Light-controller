using HidSharp;
using LightSpace.Core;

namespace LightSpace.Devices.Robobloq;

/// <summary>
/// Ищет подсветку Robobloq среди подключённых USB HID-устройств.
/// </summary>
public sealed class RobobloqDiscoverer : IDeviceDiscoverer
{
    // Страница использования 0xFF00 (vendor-defined), использование 0x01
    private const uint ControlUsage = 0xFF000001;

    public string Protocol => "Robobloq (USB)";

    public Task<IReadOnlyList<LedDevice>> DiscoverAsync(TimeSpan timeout, CancellationToken ct)
    {
        return Task.Run<IReadOnlyList<LedDevice>>(Discover, ct);
    }

    private static IReadOnlyList<LedDevice> Discover()
    {
        // Все интерфейсы производителя, с любым PID: если у ленты другой PID, это будет видно в журнале
        var vendorInterfaces = DeviceList.Local.GetHidDevices(RobobloqDevice.VendorId).ToList();
        var interfaces = vendorInterfaces.Where(device => device.ProductID == RobobloqDevice.ProductId).ToList();

        DeviceLog.WriteSearch($"Robobloq поиск: HID-интерфейсов с VID {RobobloqDevice.VendorId:X4} — {vendorInterfaces.Count}, "
            + $"из них с PID {RobobloqDevice.ProductId:X4} — {interfaces.Count}");

        foreach (var other in vendorInterfaces.Where(device => device.ProductID != RobobloqDevice.ProductId))
            DeviceLog.WriteSearch($"Robobloq поиск: интерфейс с другим PID {other.ProductID:X4} пропущен: {other.DevicePath}");

        var devices = new List<LedDevice>();

        foreach (var hidDevice in interfaces)
        {
            if (!IsControlInterface(hidDevice))
                continue;

            if (RobobloqDevice.Connect(hidDevice) is { } device)
                devices.Add(device);
        }

        DeviceLog.WriteSearch($"Robobloq поиск: найдено лент — {devices.Count}");

        return devices;
    }

    /// <summary>
    /// У ленты несколько HID-интерфейсов; команды принимает только интерфейс с vendor-страницей 0xFF00.
    /// </summary>
    private static bool IsControlInterface(HidDevice device)
    {
        try
        {
            var usages = device.GetReportDescriptor().DeviceItems
                .SelectMany(item => item.Usages.GetAllValues())
                .ToList();

            var isControl = usages.Contains(ControlUsage);

            DeviceLog.WriteSearch($"Robobloq поиск: {device.DevicePath} — использования "
                + $"{string.Join(", ", usages.Select(usage => usage.ToString("X8")))}"
                + (isControl ? " — управляющий интерфейс" : " — не управляющий, пропущен"));

            return isControl;
        }
        catch (Exception e)
        {
            // Дескриптор некоторых интерфейсов Windows не отдаёт — такие интерфейсы нам не подходят
            DeviceLog.WriteSearch($"Robobloq поиск: {device.DevicePath} — дескриптор не прочитан, пропущен: "
                + $"{e.GetType().Name}: {e.Message}");
            return false;
        }
    }
}
