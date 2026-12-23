namespace LightSpace.App.ViewModels;

/// <summary>
/// Страница главного окна.
/// </summary>
public enum AppPage
{
    Monitors,

    /// <summary>
    /// Dota 2 и программы, у которых своя подсветка.
    /// </summary>
    Games,

    Settings,

    /// <summary>
    /// Эффект одного устройства, открытого в боковом меню.
    /// </summary>
    Device
}

/// <summary>
/// Найденное устройство в левом меню окна: открывает выбор его эффекта.
/// </summary>
public sealed record DeviceNavOption(LiveDeviceViewModel Device)
{
    public string Id => Device.Id;

    public string Title => Device.Name;

    public override string ToString() => Title;
}
