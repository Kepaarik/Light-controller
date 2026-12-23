using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LightSpace.App.Services;

namespace LightSpace.App.Controls;

/// <summary>
/// Поле сочетания клавиш: после щелчка запоминает следующее нажатое сочетание. Esc оставляет прежнее, Backspace и Delete
/// убирают его.
/// </summary>
public sealed class HotkeyField : Button
{
    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys), typeof(string), typeof(HotkeyField),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((HotkeyField)d).UpdateText()));

    private bool _isCapturing;

    public HotkeyField()
    {
        UpdateText();
    }

    /// <summary>
    /// Сочетание текстом, например «Ctrl+Alt+Home»; пусто — не назначено.
    /// </summary>
    public string Keys
    {
        get => (string)GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    protected override void OnClick()
    {
        base.OnClick();

        Focus();
        SetCapturing(true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // С Alt настоящая клавиша приходит отдельно
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (!_isCapturing)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        var hotkey = new Hotkey(Keyboard.Modifiers, key);

        if (hotkey.IsValid)
        {
            SetCurrentValue(KeysProperty, hotkey.ToString());
        }
        else if (key is Key.Back or Key.Delete)
        {
            SetCurrentValue(KeysProperty, "");
        }
        else if (key == Key.Tab)
        {
            // Tab без Ctrl и Alt уводит с поля, как обычно
            SetCapturing(false);
            return;
        }
        else if (key != Key.Escape)
        {
            // Нажат только Ctrl или обычная буква — ждём сочетание дальше
            e.Handled = true;
            return;
        }

        SetCapturing(false);
        e.Handled = true;
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        SetCapturing(false);
    }

    private void SetCapturing(bool isCapturing)
    {
        _isCapturing = isCapturing;
        UpdateText();
    }

    private void UpdateText()
    {
        Content = _isCapturing ? "Нажмите сочетание" : string.IsNullOrEmpty(Keys) ? "Не назначено" : Keys;
    }
}
