using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Главное окно: профиль на время матча Dota 2.
/// </summary>
public sealed partial class MainViewModel
{
    // Что играло на устройствах до матча и какой профиль был отмечен; null — профиль матча сейчас не включён
    private List<DeviceLightingConfig>? _lightingBeforeMatch;
    private ProfileOption? _profileBeforeMatch;

    /// <summary>
    /// Страница «Dota 2»: подключение игры, вспышки на события и профиль на время матча.
    /// </summary>
    public DotaViewModel Dota { get; }

    /// <summary>
    /// Матч начался или закончился. С началом включается выбранный профиль, после конца возвращается то, что играло до него.
    /// </summary>
    private void OnDotaMatchChanged(bool isInMatch)
    {
        if (isInMatch)
            StartMatchProfile();
        else
            EndMatchProfile();
    }

    private void StartMatchProfile()
    {
        // Профиль включается один раз за матч: игра может сообщить о начале повторно
        if (!_config.Dota.IsProfileSwitchEnabled || _lightingBeforeMatch != null)
            return;

        var profile = Profiles.FirstOrDefault(p => p.Settings.Id == _config.Dota.ProfileId);

        if (profile == null)
            return;

        _lightingBeforeMatch = _config.DeviceLighting.Select(l => l.Clone()).ToList();
        _profileBeforeMatch = Profiles.FirstOrDefault(p => p.IsActive);

        ApplyProfile(profile);
    }

    private void EndMatchProfile()
    {
        if (_lightingBeforeMatch == null)
            return;

        var restore = _config.Dota.RestoreAfterMatch;

        RestoreLightingBeforeMatch();

        if (!restore)
            return;

        // Открытая страница устройства и список слева показывают вернувшуюся подсветку
        Lighting.Reload();
        RefreshDeviceNav();

        OnContentChanged();
    }

    /// <summary>
    /// Возвращает устройствам подсветку, которая играла до матча, если так настроено, и забывает матч.
    /// </summary>
    private void RestoreLightingBeforeMatch()
    {
        var before = _lightingBeforeMatch;
        var profileBefore = _profileBeforeMatch;

        _lightingBeforeMatch = null;
        _profileBeforeMatch = null;

        if (before == null || !_config.Dota.RestoreAfterMatch)
            return;

        _config.ApplyProfile(new ProfileConfig { DeviceLighting = before });
        DropUnavailableContent();

        // Профиль матча больше не играет: при переходе на другой он не должен запомнить прежнюю подсветку
        SetActiveProfile(profileBefore);
        _lastPreset = profileBefore;
    }
}
