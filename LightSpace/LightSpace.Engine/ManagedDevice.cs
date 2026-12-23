using LightSpace.Core.Config;
using LightSpace.Devices;
using LightSpace.Engine.Output;
using LightSpace.Engine.Space;

namespace LightSpace.Engine;

/// <summary>
/// Состояние связи с устройством.
/// </summary>
public enum DeviceStatus
{
    /// <summary>Устройство известно по прошлым запускам, но при последнем поиске не нашлось.</summary>
    NotFound,

    /// <summary>Устройство подключено и принимает команды.</summary>
    Connected,

    /// <summary>Устройство найдено, но для управления ему чего-то не хватает, например ключа.</summary>
    NeedsSetup,

    /// <summary>Устройство подключено, но последняя команда до него не дошла.</summary>
    Failing
}

/// <summary>
/// Известное приложению устройство: его сохранённые настройки и, пока оно подключено, драйвер и вывод кадров.
/// </summary>
public sealed class ManagedDevice
{
    public ManagedDevice(DeviceConfig settings)
    {
        Settings = settings;
    }

    /// <summary>
    /// Сохраняемые настройки устройства; живут в конфиге приложения.
    /// </summary>
    public DeviceConfig Settings { get; }

    public string Id => Settings.Id;

    /// <summary>
    /// Имя устройства: своё имя пользователя, если оно есть, иначе имя от драйвера.
    /// </summary>
    public string Name => string.IsNullOrWhiteSpace(Settings.CustomName) ? Device?.Name ?? Settings.Name : Settings.CustomName;

    public string Protocol => Device?.Protocol ?? Settings.Protocol;

    public string Address => Device?.Address ?? Settings.Address;

    /// <summary>
    /// Вывод кадров на устройство; null, пока устройство не подключено.
    /// </summary>
    public DeviceOutput? Output { get; private set; }

    /// <summary>
    /// Драйвер подключённого устройства; null, пока устройство не подключено.
    /// </summary>
    public LedDevice? Device => Output?.Device;

    /// <summary>
    /// Возможности подключённого устройства; null, пока устройство не подключено.
    /// </summary>
    public DeviceCapabilities? Capabilities => Device?.Capabilities;

    /// <summary>
    /// Пространство устройства по его возможностям; пока устройство не подключено и возможности неизвестны, оно — одна точка.
    /// </summary>
    public DeviceGeometry Geometry => Capabilities is { } capabilities ? DeviceGeometry.For(Id, capabilities) : DeviceGeometry.Single(Id);

    public DeviceStatus Status
    {
        get
        {
            if (Output == null)
                return DeviceStatus.NotFound;

            if (!Output.Device.IsReady)
                return DeviceStatus.NeedsSetup;

            return Output.Diagnostics.IsFailing ? DeviceStatus.Failing : DeviceStatus.Connected;
        }
    }

    /// <summary>
    /// Пояснение к состоянию: чего не хватает устройству или почему не дошла команда; null, если всё в порядке.
    /// </summary>
    public string? StatusText => Status switch
    {
        DeviceStatus.NeedsSetup => Output?.Device.StatusText,
        DeviceStatus.Failing => Output?.Diagnostics.LastError,
        _ => null
    };

    /// <summary>
    /// Подключает найденное устройство: запоминает, как оно называется и где находится, и открывает вывод кадров.
    /// </summary>
    public void Connect(LedDevice device, bool isLightingEnabled)
    {
        Disconnect();

        Settings.Name = device.Name;
        Settings.Protocol = device.Protocol;
        Settings.Address = device.Address;

        Output = new DeviceOutput(device, isLightingEnabled);
    }

    /// <summary>
    /// Останавливает вывод и закрывает соединение с устройством.
    /// </summary>
    public void Disconnect()
    {
        if (Output is not { } output)
            return;

        // Устройство считается отключённым, даже если его соединение закроется с ошибкой
        Output = null;
        output.Dispose();

        try
        {
            output.Device.Dispose();
        }
        catch (Exception e)
        {
            // Выдернутый из USB порт может не дать закрыть себя: поиску и выходу из приложения это не мешает
            output.Device.WriteLog($"«{Name}»: соединение закрыто с ошибкой: {e.GetType().Name}: {e.Message}");
        }
    }
}
