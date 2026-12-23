using System.Windows.Input;

namespace LightSpace.App.Services;

/// <summary>
/// Сочетание клавиш, например «Ctrl+Alt+Home».
/// </summary>
public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
{
    /// <summary>
    /// Сочетание годится для работы из любой программы: в нём есть Ctrl, Alt или Win и обычная клавиша. Без них
    /// приложение отобрало бы клавишу у набора текста.
    /// </summary>
    public bool IsValid => (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0
        && Key is not (Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.System or Key.DeadCharProcessed or Key.ImeProcessed);

    /// <summary>
    /// Читает сочетание из текста.
    /// </summary>
    /// <returns>true — текст — годное сочетание; тогда оно записано в hotkey.</returns>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;

        var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;

        foreach (var part in parts[..^1])
        {
            switch (part)
            {
                case "Ctrl":
                    modifiers |= ModifierKeys.Control;
                    break;
                case "Alt":
                    modifiers |= ModifierKeys.Alt;
                    break;
                case "Shift":
                    modifiers |= ModifierKeys.Shift;
                    break;
                case "Win":
                    modifiers |= ModifierKeys.Windows;
                    break;
                default:
                    return false;
            }
        }

        var name = parts[^1];

        // Цифру перечисление приняло бы за номер клавиши
        if (name.Length == 1 && char.IsAsciiDigit(name[0]))
            name = "D" + name;

        if (name.Length == 0 || char.IsAsciiDigit(name[0]) || !Enum.TryParse<Key>(name, out var key))
            return false;

        hotkey = new Hotkey(modifiers, key);

        return hotkey.IsValid;
    }

    public override string ToString()
    {
        var parts = new List<string>();

        if (Modifiers.HasFlag(ModifierKeys.Control))
            parts.Add("Ctrl");

        if (Modifiers.HasFlag(ModifierKeys.Alt))
            parts.Add("Alt");

        if (Modifiers.HasFlag(ModifierKeys.Shift))
            parts.Add("Shift");

        if (Modifiers.HasFlag(ModifierKeys.Windows))
            parts.Add("Win");

        // У этих клавиш в перечислении два имени, и своё текстовое оно показывает не то, что на клавише
        parts.Add(Key switch
        {
            Key.PageUp => "PageUp",
            Key.PageDown => "PageDown",
            Key.Enter => "Enter",
            >= Key.D0 and <= Key.D9 => ((char)('0' + (Key - Key.D0))).ToString(),
            _ => Key.ToString()
        });

        return string.Join("+", parts);
    }
}
