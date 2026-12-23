using LightSpace.Core.Config;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Главное окно: пресет на время матча Dota 2 или пока запущена игра либо другая программа.
/// </summary>
public sealed partial class MainViewModel
{
    // Что играло до игры; null — пресет игры сейчас не включён
    private LightingState? _beforeGame;

    // Пресет, который играет из-за игры, и включил ли его матч Dota 2, а не запущенная программа
    private ProfileOption? _gamePreset;
    private bool _isMatchPreset;

    private bool _isInMatch;

    /// <summary>
    /// Dota 2 в разделе «Игры»: подключение игры, цвета событий и пресет на время матча.
    /// </summary>
    public DotaViewModel Dota { get; }

    /// <summary>
    /// Раздел «Игры»: Dota 2 и программы со своей подсветкой.
    /// </summary>
    public GamesViewModel Games { get; }

    private void OnDotaMatchChanged(bool isInMatch)
    {
        _isInMatch = isInMatch;
        RefreshGamePreset();
    }

    private void OnDotaEdited()
    {
        OnContentChanged();
        RefreshGamePreset();
    }

    /// <summary>
    /// Включает пресет матча или запущенной программы, а когда играть больше нечему, возвращает прежнюю подсветку.
    /// </summary>
    private void RefreshGamePreset()
    {
        // Матч важнее: Dota 2 подсвечивает его сама, а программы при этом могут быть запущены рядом
        var match = _isInMatch && _config.Dota.IsProfileSwitchEnabled ? Dota.SelectedProfile : null;
        var wanted = match ?? Games.RunningPreset;

        // Пресет включается один раз: подсветку, которую поменяли во время игры, проверка не возвращает
        if (wanted == _gamePreset)
            return;

        // Подсветка сменится сама: настройка пресета записала бы в него уже чужую
        if (EditedPreset != null)
            StopPresetEdit();

        if (wanted == null)
        {
            if (RestoreLightingBeforeGame())
                ShowChangedLighting();

            RefreshPresetChange();
        }
        else
        {
            if (_beforeGame == null)
            {
                RememberLighting();
                _beforeGame = _known;
            }

            _gamePreset = wanted;
            _isMatchPreset = match != null;

            ShowPreset(wanted);
        }

        // Отменяют свои правки, а не то, что включила игра
        ClearUndo();
    }

    /// <summary>
    /// Возвращает устройствам подсветку, которая играла до игры, если так настроено, и забывает игру.
    /// </summary>
    /// <returns>true — подсветка вернулась.</returns>
    private bool RestoreLightingBeforeGame()
    {
        var before = _beforeGame;
        var isRestored = before != null && (!_isMatchPreset || _config.Dota.RestoreAfterMatch);

        _beforeGame = null;
        _gamePreset = null;
        _isMatchPreset = false;

        if (isRestored)
            ApplyState(before!);

        return isRestored;
    }

    /// <summary>
    /// Во время игры пришло время другого пресета: он включится, когда игра закончится.
    /// </summary>
    private void PlayAfterGame(ProfileOption preset, LightingState before)
    {
        var saved = preset.Settings.DeviceLighting;

        // Устройства, которых в пресете нет, вернутся к своей прежней подсветке
        var others = before.Lighting.Where(l => saved.All(s => s.DeviceId != l.DeviceId));

        _beforeGame = new LightingState(saved.Select(l => l.Clone()).Concat(others).ToList(), preset);
    }
}
