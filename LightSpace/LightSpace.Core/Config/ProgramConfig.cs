namespace LightSpace.Core.Config;

/// <summary>
/// Игра или другая программа со своей подсветкой: пока она запущена, играет её пресет.
/// </summary>
public sealed class ProgramConfig
{
    /// <summary>
    /// Имя процесса без .exe, например «vlc».
    /// </summary>
    public string ProcessName { get; set; } = "";

    /// <summary>
    /// Название программы для списка, например «VLC media player».
    /// </summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// Пресет, который играет, пока программа запущена; null — ещё не выбран.
    /// </summary>
    public string? ProfileId { get; set; }

    public bool IsEnabled { get; set; } = true;
}
