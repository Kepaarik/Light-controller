namespace LightSpace.App.ViewModels;

/// <summary>
/// Встроенный эффект в списке вкладки «Контроллер».
/// </summary>
public sealed class BuiltinTileViewModel
{
    public BuiltinTileViewModel(BuiltinEffectGroup group)
    {
        Group = group;
    }

    public BuiltinEffectGroup Group { get; }

    public string Title => Group.Title;
}
