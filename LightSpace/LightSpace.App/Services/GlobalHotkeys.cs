using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace LightSpace.App.Services;

/// <summary>
/// Горячие клавиши, которые работают из любой программы, даже когда окно приложения спрятано. Живёт в потоке окна.
/// </summary>
public sealed class GlobalHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    // Окно без вида и места на экране: только принимает сообщения Windows
    private static readonly IntPtr MessageOnlyParent = new(-3);

    private readonly HwndSource _window;
    private readonly Dictionary<int, Action> _actions = new();

    private int _lastId;

    public GlobalHotkeys()
    {
        _window = new HwndSource(new HwndSourceParameters("Light Space: горячие клавиши") { ParentWindow = MessageOnlyParent, WindowStyle = 0 });
        _window.AddHook(OnMessage);
    }

    /// <summary>
    /// Назначает сочетанию действие. canRepeat — действие повторяется, пока клавиши держат.
    /// </summary>
    /// <returns>false — сочетание уже занято, например другой программой.</returns>
    public bool Register(Hotkey hotkey, bool canRepeat, Action pressed)
    {
        var id = ++_lastId;

        // Значения ModifierKeys совпадают с флагами Windows
        var modifiers = (uint)hotkey.Modifiers | (canRepeat ? 0 : ModNoRepeat);

        if (!RegisterHotKey(_window.Handle, id, modifiers, (uint)KeyInterop.VirtualKeyFromKey(hotkey.Key)))
            return false;

        _actions[id] = pressed;

        return true;
    }

    /// <summary>
    /// Отпускает все сочетания: они снова доступны другим программам.
    /// </summary>
    public void Clear()
    {
        foreach (var id in _actions.Keys)
            UnregisterHotKey(_window.Handle, id);

        _actions.Clear();
    }

    public void Dispose()
    {
        Clear();
        _window.Dispose();
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && _actions.TryGetValue(wParam.ToInt32(), out var pressed))
        {
            handled = true;
            pressed();
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
