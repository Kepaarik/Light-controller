namespace LightSpace.Core.Config;

/// <summary>
/// Горячие клавиши, которые работают из любой программы. Сочетание записано текстом, например «Ctrl+Alt+Home»;
/// пусто — действию клавиши не назначены.
/// </summary>
public sealed class HotkeysConfig
{
    /// <summary>
    /// Приложение слушает горячие клавиши. По умолчанию выключено: сочетания могут быть заняты другими программами.
    /// </summary>
    public bool IsEnabled { get; set; }

    /// <summary>
    /// Выключить всю подсветку или включить её обратно.
    /// </summary>
    public string ToggleLighting { get; set; } = "Ctrl+Alt+Home";

    public string NextPreset { get; set; } = "Ctrl+Alt+Insert";

    public string BrightnessUp { get; set; } = "Ctrl+Alt+PageUp";

    public string BrightnessDown { get; set; } = "Ctrl+Alt+PageDown";

    /// <summary>
    /// Приводит значения к допустимым: файл могли поправить руками.
    /// </summary>
    public void Normalize()
    {
        ToggleLighting ??= "";
        NextPreset ??= "";
        BrightnessUp ??= "";
        BrightnessDown ??= "";
    }
}
