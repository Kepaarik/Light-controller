using System.Text.Json;

namespace LightSpace.Core.Config;

/// <summary>
/// Подсветка одного устройства: что на нём играет и с какой яркостью.
/// </summary>
public sealed class DeviceLightingConfig
{
    /// <summary>
    /// Устройство, которому принадлежит подсветка.
    /// </summary>
    public string DeviceId { get; set; } = "";

    /// <summary>
    /// Яркость подсветки устройства, 0–100 %.
    /// </summary>
    public int Brightness { get; set; } = 100;

    /// <summary>
    /// Что играет на устройстве.
    /// </summary>
    public ContentConfig Content { get; set; } = new();

    /// <summary>
    /// Подсветка устройства с содержимым content и яркостью brightness.
    /// </summary>
    public static DeviceLightingConfig For(string deviceId, ContentConfig content, int brightness)
    {
        return new DeviceLightingConfig { DeviceId = deviceId, Content = content, Brightness = brightness };
    }

    /// <summary>
    /// Независимая копия: правки копии не меняют оригинал.
    /// </summary>
    public DeviceLightingConfig Clone()
    {
        return For(DeviceId, Content.Clone(), Brightness);
    }

    /// <summary>
    /// Светится ли устройство так же, как с подсветкой other: та же яркость и то же содержимое. Настройки, которые сейчас
    /// не играют, например музыки, пока идёт эффект, не считаются.
    /// </summary>
    public bool PlaysSameAs(DeviceLightingConfig other)
    {
        return Brightness == other.Brightness && Content.Kind == other.Content.Kind && Playing(this) == Playing(other);
    }

    // Настройки того, что играет, одной строкой: в них словари, и по одному полю сравнивать долго
    private static string Playing(DeviceLightingConfig lighting)
    {
        var content = lighting.Content;

        return content.Kind switch
        {
            ContentKind.Screen => JsonSerializer.Serialize(content.Screen),
            ContentKind.Music => JsonSerializer.Serialize(content.Music),
            ContentKind.Builtin => JsonSerializer.Serialize(new
            {
                Effect = content.Builtin.Effects.GetValueOrDefault(lighting.DeviceId),
                content.Builtin.Speed,
                Color = content.Builtin.UseColor ? content.Builtin.Color : null
            }),
            _ => content.EffectId + JsonSerializer.Serialize(Sorted(content.Effects.GetValueOrDefault(content.EffectId)))
        };
    }

    // Порядок настроек зависит от того, в каком порядке их меняли
    private static object? Sorted(EffectValuesConfig? values)
    {
        return values == null || values.Numbers.Count + values.Colors.Count == 0 ? null : new
        {
            Numbers = new SortedDictionary<string, double>(values.Numbers),
            Colors = new SortedDictionary<string, string>(values.Colors)
        };
    }

    /// <summary>
    /// Приводит значения к допустимым: файл могли поправить руками.
    /// </summary>
    public void Normalize()
    {
        DeviceId ??= "";
        Brightness = Math.Clamp(Brightness, 0, 100);
        Content ??= new ContentConfig();
        Content.Normalize();
    }
}
