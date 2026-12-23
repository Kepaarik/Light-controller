using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LightSpace.Core.Config;
using LightSpace.Engine.Effects;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Редактор содержимого-эффекта: список эффектов и настройки выбранного. Правит содержимое открытого устройства;
/// все правки сразу попадают в него.
/// </summary>
public sealed partial class EffectEditorViewModel : ObservableObject
{
    private readonly Action _changed;

    private ContentConfig? _content;
    private EffectTileViewModel _selectedTile;
    private bool _isPlaying = true;

    /// <summary>
    /// changed вызывается после каждой правки: выбора эффекта и изменения его настроек.
    /// </summary>
    public EffectEditorViewModel(Action changed)
    {
        _changed = changed;

        // Выбранный эффект берётся у содержимого, когда его открывают
        Tiles = EffectLibrary.All
            .Select(e => new EffectTileViewModel(e))
            .ToList();

        _selectedTile = Tiles[0];
    }

    /// <summary>
    /// Плитки галереи по разделам: цвета, движение, природа.
    /// </summary>
    public IReadOnlyList<EffectTileViewModel> Tiles { get; }

    /// <summary>
    /// Эффект из галереи сейчас играет — тогда его плитка выделена. Пока играет другое, например встроенный эффект
    /// устройства, плитка не выделена, а выбор любой плитки включает эффект.
    /// </summary>
    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            if (SetProperty(ref _isPlaying, value))
                OnPropertyChanged(nameof(SelectedTile));
        }
    }

    /// <summary>
    /// Эффект, который играет в открытом содержимом; null — играет не эффект из галереи.
    /// </summary>
    public EffectTileViewModel? SelectedTile
    {
        get => _isPlaying ? _selectedTile : null;
        set
        {
            // Галерея сбрасывает выбор в null, когда пересобирает плитки, — играющий эффект от этого не меняется
            if (value == null || _content == null)
                return;

            // Тот же эффект, пока играет другое, — включается снова
            if (value == _selectedTile)
            {
                if (!_isPlaying)
                    _changed();

                OnPropertyChanged();
                return;
            }

            _selectedTile = value;
            OnPropertyChanged();

            _content.EffectId = value.Definition.Id;
            BuildParameters();
            _changed();
        }
    }

    /// <summary>
    /// Настройки выбранного эффекта.
    /// </summary>
    public ObservableCollection<EffectParameterViewModel> Parameters { get; } = new();

    /// <summary>
    /// Открывает содержимое для правки; null — ничего не открыто.
    /// </summary>
    public void Edit(ContentConfig? content)
    {
        _content = content;

        if (content == null)
        {
            Parameters.Clear();
            return;
        }

        _selectedTile = Tiles.FirstOrDefault(t => t.Definition.Id == content.EffectId) ?? Tiles[0];
        OnPropertyChanged(nameof(SelectedTile));
        BuildParameters();
    }

    /// <summary>
    /// Пересобирает настройки под выбранный эффект; правки пишутся в его сохранённые настройки.
    /// </summary>
    private void BuildParameters()
    {
        Parameters.Clear();

        if (_content == null)
            return;

        var values = ValuesConfigOf(_content, _selectedTile.Definition);

        foreach (var parameter in _selectedTile.Definition.Parameters)
        {
            EffectParameterViewModel item = parameter.Kind switch
            {
                EffectParameterKind.Color => new ColorParameterViewModel(parameter, values, _changed),
                EffectParameterKind.Choice => new ChoiceParameterViewModel(parameter, values, _changed),
                EffectParameterKind.Toggle => new ToggleParameterViewModel(parameter, values, _changed),
                _ => new NumberParameterViewModel(parameter, values, _changed)
            };

            Parameters.Add(item);
        }
    }

    /// <summary>
    /// Сохранённые настройки эффекта; заводятся пустыми, если эффект ещё не настраивали.
    /// </summary>
    private static EffectValuesConfig ValuesConfigOf(ContentConfig content, EffectDefinition effect)
    {
        var effects = content.Effects;

        if (!effects.TryGetValue(effect.Id, out var values))
        {
            values = new EffectValuesConfig();
            effects[effect.Id] = values;
        }

        return values;
    }
}
