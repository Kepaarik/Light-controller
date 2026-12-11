namespace LightSpace.App.ViewModels;

/// <summary>
/// Страница главного окна.
/// </summary>
public enum AppPage
{
    Monitors,

    /// <summary>
    /// Синхронизация подсветки с матчем Dota 2.
    /// </summary>
    Dota,

    Settings,

    /// <summary>
    /// Эффект одного устройства, открытого в боковом меню.
    /// </summary>
    Device
}

/// <summary>
/// Найденное устройство в левом меню окна: открывает выбор его эффекта. Рядом со значком — живой цвет устройства.
/// </summary>
public sealed record DeviceNavOption(LiveDeviceViewModel Device)
{
    public string Id => Device.Id;

    public string Title => Device.Name;

    public string Icon => Device.Icon;

    public override string ToString() => Title;
}
