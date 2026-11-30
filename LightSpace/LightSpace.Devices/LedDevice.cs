using LightSpace.Core;

namespace LightSpace.Devices;

/// <summary>
/// Светодиодная лента, найденная при поиске, независимо от способа подключения.
/// </summary>
public abstract class LedDevice : IDisposable
{
    /// <summary>
    /// Постоянный идентификатор устройства; используется для хранения состава групп между запусками.
    /// </summary>
    public abstract string Id { get; }

    public abstract string Name { get; }

    public abstract string Protocol { get; }

    public abstract string Address { get; }

    /// <summary>
    /// Готово ли устройство принимать команды.
    /// </summary>
    public virtual bool IsReady => true;

    /// <summary>
    /// Пояснение, почему устройством пока нельзя управлять; null, если всё в порядке.
    /// </summary>
    public virtual string? StatusText => null;

    /// <summary>
    /// Как часто устройство может принимать кадры эффекта. По умолчанию 20 кадров в секунду — больше ленты
    /// по Bluetooth и Wi-Fi не выдерживают, сколько бы кадров ни считали эффекты.
    /// </summary>
    public virtual TimeSpan MinFrameInterval => TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Устройство могли выключить с пульта или телефона, а цвета и эффекты его не включают — после подключения
    /// ему первым делом отправляется включение.
    /// </summary>
    public virtual bool NeedsPowerOnAtStart => false;

    /// <summary>
    /// Кадр, который не меняется, можно не отправлять каждый раз, а повторять изредка. false — устройство показывает
    /// кадр с задержкой в несколько команд, и каждый кадр должен уходить, иначе новый цвет доходит до него через секунды.
    /// </summary>
    public virtual bool CanSkipSameFrames => true;

    /// <summary>
    /// Что устройство умеет: адресное ли оно, сколько у него светодиодов, как часто принимает кадры, есть ли раскладка клавиш.
    /// </summary>
    public DeviceCapabilities Capabilities => new(
        this is IAddressableLedDevice strip ? strip.LedCount : 0,
        MinFrameInterval,
        this is IKeyboardDevice keyboard ? keyboard.Keys : Array.Empty<KeyboardKey>());

    public abstract Task SetPowerAsync(bool isOn, CancellationToken ct = default);

    /// <summary>
    /// Устанавливает цвет ленты с заданной яркостью (0–100 %).
    /// </summary>
    public abstract Task SetColorAsync(RgbColor color, int brightness, CancellationToken ct = default);

    /// <summary>
    /// Останавливает эффект, который устройство играет само, и стирает показанные цвета: следующий эффект начинается
    /// на чистом устройстве. Устройство, которое только показывает присланные цвета, сбрасывать нечего.
    /// </summary>
    public virtual Task ResetAsync(CancellationToken ct = default)
    {
        return Task.CompletedTask;
    }

    /// <summary>
    /// Добавляет строку в журнал этого устройства.
    /// </summary>
    public void WriteLog(string message)
    {
        DeviceLog.WriteDevice(Id, Name, message);
    }

    public virtual void Dispose()
    {
    }
}
