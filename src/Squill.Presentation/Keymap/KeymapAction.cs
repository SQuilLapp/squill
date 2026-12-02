namespace Squill.Presentation.Keymap;

/// <summary>Where a shortcut is active; two actions of the same scope cannot share a gesture.</summary>
public enum KeymapScope
{
    /// <summary>Anywhere in the window.</summary>
    Global,

    /// <summary>While the script editor has the focus.</summary>
    Editor,

    /// <summary>While a result grid has the focus.</summary>
    Grid,
}

/// <summary>An action that has a keyboard shortcut.</summary>
/// <param name="Id">The stable id; the palette actions keep their <c>PaletteAction.Id</c>.</param>
/// <param name="Scope">Where the shortcut is active.</param>
/// <param name="Default">The default gesture text.</param>
public sealed record KeymapAction(string Id, KeymapScope Scope, string Default)
{
    /// <summary>Gets the <c>UiText</c> key of the action's title.</summary>
    public string TitleKey => "keymap.action" + "." + Id;
}
