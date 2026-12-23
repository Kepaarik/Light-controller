using LightSpace.Engine.Effects;

namespace LightSpace.App.ViewModels;

/// <summary>
/// Эффект в списке вкладки «Мои».
/// </summary>
public sealed class EffectTileViewModel
{
    public EffectTileViewModel(EffectDefinition definition)
    {
        Definition = definition;
    }

    public EffectDefinition Definition { get; }

    public string Title => Definition.Title;
}
