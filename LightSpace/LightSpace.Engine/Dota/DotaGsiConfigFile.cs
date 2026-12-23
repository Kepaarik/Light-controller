using System.Diagnostics;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LightSpace.Engine.Dota;

/// <summary>
/// Файл интеграции в папке Dota 2: по нему игра узнаёт, куда и что присылать. Игра читает его только при запуске.
/// </summary>
public static partial class DotaGsiConfigFile
{
    private const string GameDirectoryName = "dota 2 beta";
    private const string FileName = "gamestate_integration_lightspace.cfg";

    /// <summary>
    /// Находит папку Dota 2 среди библиотек Steam; null — игры не нашлось.
    /// </summary>
    public static string? FindGameFolder()
    {
        try
        {
            foreach (var library in SteamLibraries())
            {
                var folder = Path.Combine(library, "steamapps", "common", GameDirectoryName);

                if (IsGameFolder(folder))
                    return folder;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            // Список библиотек Steam занят или испорчен: папку игры можно выбрать руками
            Trace.TraceWarning($"Light Space: не удалось прочитать библиотеки Steam: {e.Message}");
        }

        return null;
    }

    /// <summary>
    /// В папке лежит Dota 2.
    /// </summary>
    public static bool IsGameFolder(string? folder)
    {
        return !string.IsNullOrWhiteSpace(folder) && Directory.Exists(Path.Combine(folder, "game", "dota"));
    }

    /// <summary>
    /// Файл интеграции уже записан в папку игры.
    /// </summary>
    public static bool IsInstalled(string? folder)
    {
        return IsGameFolder(folder) && File.Exists(PathIn(folder!));
    }

    /// <summary>
    /// Файл интеграции записан в папку игры и содержит этот секрет; файл без него (от прежней версии) игра присылает
    /// без секрета, и приёмник его не примет.
    /// </summary>
    public static bool IsCurrent(string? folder, string token)
    {
        return IsInstalled(folder) && File.ReadAllText(PathIn(folder!)) == Content(token);
    }

    /// <summary>
    /// Записывает файл интеграции с секретом token в папку игры.
    /// </summary>
    public static void Install(string folder, string token)
    {
        var path = PathIn(folder);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Content(token));
    }

    /// <summary>
    /// Убирает файл интеграции из папки игры; если его там нет, ничего не происходит.
    /// </summary>
    public static void Uninstall(string folder)
    {
        var path = PathIn(folder);

        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>
    /// Текст файла: адрес приёмника, секрет token, который игра добавляет к каждому состоянию, и то, какие разделы
    /// состояния нужны. Присылать просим раз в десятую долю секунды при изменениях и раз в пять секунд без них.
    /// </summary>
    public static string Content(string token)
    {
        return $$"""
            "Light Space"
            {
                "uri"       "{{DotaGsiListener.Address}}"
                "timeout"   "5.0"
                "buffer"    "0.1"
                "throttle"  "0.1"
                "heartbeat" "5.0"
                "auth"
                {
                    "token" "{{token}}"
                }
                "data"
                {
                    "provider"  "1"
                    "map"       "1"
                    "player"    "1"
                    "hero"      "1"
                    "abilities" "1"
                }
            }
            """;
    }

    private static string PathIn(string folder)
    {
        return Path.Combine(folder, "game", "dota", "cfg", "gamestate_integration", FileName);
    }

    /// <summary>
    /// Папка Steam и остальные библиотеки, которые Steam перечисляет у себя.
    /// </summary>
    private static IEnumerable<string> SteamLibraries()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

        if (string.IsNullOrWhiteSpace(steam))
            yield break;

        steam = Path.GetFullPath(steam);

        yield return steam;

        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");

        if (!File.Exists(list))
            yield break;

        foreach (Match match in LibraryPath().Matches(File.ReadAllText(list)))
        {
            // В файле Steam пути записаны с удвоенными обратными чертами
            var library = match.Groups[1].Value.Replace(@"\\", @"\");

            if (!string.Equals(Path.GetFullPath(library), steam, StringComparison.OrdinalIgnoreCase))
                yield return library;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
