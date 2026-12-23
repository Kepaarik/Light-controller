namespace LightSpace.App.ViewModels;

/// <summary>
/// Число устройств словами: «1 устройство», «3 устройства», «5 устройств».
/// </summary>
public static class DeviceWords
{
    public static string Count(int count)
    {
        var word = (count % 100) is >= 11 and <= 14 ? "устройств"
            : (count % 10) switch { 1 => "устройство", 2 or 3 or 4 => "устройства", _ => "устройств" };

        return $"{count} {word}";
    }
}
