namespace LightSpace.Devices;

/// <summary>
/// Возможности устройства: число адресных светодиодов (0 — вся лента светится одним цветом)
/// и клавиши с подсветкой, если это клавиатура.
/// </summary>
public sealed record DeviceCapabilities(int LedCount, IReadOnlyList<KeyboardKey> Keys)
{
    /// <summary>
    /// Каждому светодиоду можно задать свой цвет.
    /// </summary>
    public bool IsAddressable => LedCount > 0;

    /// <summary>
    /// Устройство — клавиатура с раскладкой клавиш.
    /// </summary>
    public bool IsKeyboard => Keys.Count > 0;
}
