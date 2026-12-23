using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Вариант ориентации монитора.
/// </summary>
public sealed record RotationOption(MonitorRotation Rotation, string Title)
{
    public static IReadOnlyList<RotationOption> All { get; } = new RotationOption[]
    {
        new(MonitorRotation.None, "Как в Windows"),
        new(MonitorRotation.Clockwise90, "Повёрнут по часовой (90°)"),
        new(MonitorRotation.Upside180, "Вверх ногами (180°)"),
        new(MonitorRotation.CounterClockwise270, "Повёрнут против часовой (270°)")
    };
}

/// <summary>
/// Устройство, которое можно повесить вокруг монитора; Id null — «Без ленты».
/// </summary>
/// <param name="LedCount">Светодиодов у адресной ленты; 0 — устройство одного цвета, null — сейчас не подключено.</param>
public sealed record MonitorDeviceOption(string? Id, string Name, int? LedCount);
