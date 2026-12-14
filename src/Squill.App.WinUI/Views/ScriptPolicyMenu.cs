using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Squill.Platform.Settings;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.App.WinUI.Views;

/// <summary>The menu of the Script split button: what a script run does after a failed statement; built from plain items in code (data-bound item lists break under Native AOT).</summary>
internal static class ScriptPolicyMenu
{
    private const string Group = "ScriptPolicy";

    /// <summary>Builds the menu; its items are rebuilt each time it opens so the check follows the view-model.</summary>
    /// <param name="tab">The tab whose policy the menu edits.</param>
    /// <returns>The flyout to assign to the split button.</returns>
    public static MenuFlyout Build(QueryTabViewModel tab)
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft };
        menu.Opening += (_, _) => Fill(menu, tab);
        return menu;
    }

    private static void Fill(MenuFlyout menu, QueryTabViewModel tab)
    {
        menu.Items.Clear();
        menu.Items.Add(new MenuFlyoutItem { Text = UiText.Get("script.onError"), IsEnabled = false });
        var current = tab.EffectiveScriptPolicy;
        foreach (var policy in Enum.GetValues<ScriptRunPolicy>())
        {
            menu.Items.Add(new RadioMenuFlyoutItem
            {
                Text = UiText.Get($"script.policy.{policy.ToString().ToLowerInvariant()}"),
                GroupName = Group,
                IsChecked = policy == current,
                Command = tab.SetScriptPolicyCommand,
                CommandParameter = policy,
            });
        }
    }
}
