namespace LightSpace.Core;

/// <summary>
/// Раздел журнала, к которому относится строка.
/// </summary>
public enum LogCategory
{
    /// <summary>Запуск, выход, ошибки захвата экрана и звука, обновления, необработанные ошибки.</summary>
    App,

    /// <summary>Поиск, подключение и переподключение устройств, команды, которые не дошли.</summary>
    Devices,

    /// <summary>Каждая команда, ушедшая на устройство, с её байтами.</summary>
    Commands
}
