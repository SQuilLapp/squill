using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Squill.Platform.Settings;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.Avalonia.Views;

/// <summary>The menu of the Script split button: what a script run does after a failed statement; built from plain items in code.</summary>
internal static class ScriptPolicyMenu
{
    private const string Group = "ScriptPolicy";

    /// <summary>Builds the menu; its items are rebuilt each time it opens so the check follows the view-model.</summary>
    /// <param name="tab">The tab whose policy the menu edits.</param>
    /// <returns>The flyout to assign to the split button.</returns>
    public static MenuFlyout Build(QueryTabViewModel tab)
    {
        var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        menu.Opening += (_, _) => menu.ItemsSource = Items(tab);
        menu.ItemsSource = Items(tab);
        return menu;
    }

    private static List<Control> Items(QueryTabViewModel tab)
    {
        var items = new List<Control> { new MenuItem { Header = UiText.Get("script.onError"), IsEnabled = false } };
        var current = tab.EffectiveScriptPolicy;
        foreach (var policy in Enum.GetValues<ScriptRunPolicy>())
        {
            items.Add(new MenuItem
            {
                Header = UiText.Get($"script.policy.{policy.ToString().ToLowerInvariant()}"),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = Group,
                IsChecked = policy == current,
                Command = tab.SetScriptPolicyCommand,
                CommandParameter = policy,
            });
        }

        return items;
    }
}
