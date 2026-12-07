namespace LightSpace.App.ViewModels;

/// <summary>
/// Страница главного окна.
/// </summary>
public enum AppPage
{
    Monitors,

    /// <summary>
    /// Сохранённые профили подсветки и что каждый включает на устройствах.
    /// </summary>
    Profiles,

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
