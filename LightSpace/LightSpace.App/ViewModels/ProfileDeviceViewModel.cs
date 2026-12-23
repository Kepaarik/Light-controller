using LightSpace.Core.Config;
using LightSpace.Devices;
using LightSpace.Engine;
using LightSpace.Engine.Effects;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Устройство в профиле: что профиль включает на нём и с какой яркостью.
/// </summary>
public sealed class ProfileDeviceViewModel
{
    private readonly ManagedDevice? _device;

    /// <summary>
    /// device — устройство из списка известных; null, если его с тех пор забыли.
    /// </summary>
    public ProfileDeviceViewModel(DeviceLightingConfig lighting, ManagedDevice? device)
    {
        Lighting = lighting;
        _device = device;

        Name = device?.Name ?? "Забытое устройство";
    }

    /// <summary>
    /// Яркость и содержимое устройства в профиле.
    /// </summary>
    public DeviceLightingConfig Lighting { get; }

    public string Name { get; }

    /// <summary>
    /// Что профиль включает на устройстве, например «Эффект · Радуга» или «Музыка».
    /// </summary>
    public string ContentText => DescribeContent(Lighting.Content, Lighting.DeviceId, _device);

    /// <summary>
    /// Короткое описание содержимого для списка устройств профиля.
    /// </summary>
    public static string DescribeContent(ContentConfig content, string deviceId, ManagedDevice? device)
    {
        return content.Kind switch
        {
            ContentKind.Effect => $"Эффект · {EffectLibrary.FindOrSolid(content.EffectId).Title}",
            ContentKind.Music => "Музыка",
            ContentKind.Screen => "Экран",
            ContentKind.Builtin => DescribeBuiltin(content.Builtin, deviceId, device),
            _ => "—"
        };
    }

    // Название встроенного эффекта известно, только пока устройство подключено: набор эффектов сообщает контроллер
    private static string DescribeBuiltin(BuiltinConfig builtin, string deviceId, ManagedDevice? device)
    {
        var effectId = builtin.Effects.GetValueOrDefault(deviceId);

        var title = device?.Device is IBuiltinEffectsDevice builtinDevice
            ? builtinDevice.BuiltinEffects.FirstOrDefault(e => e.Id == effectId)?.Title
            : null;

        return title != null ? $"Встроенный · {title}" : "Встроенный эффект";
    }
}
