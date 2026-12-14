using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Updates;

namespace Squill.App.WinUI.Views;

/// <summary>Shows the exact text of the issue link and asks before the browser opens.</summary>
internal static class IssueReportDialog
{
    /// <summary>Shows the confirmation over a window.</summary>
    /// <param name="root">The content of the window that owns the dialog.</param>
    /// <param name="report">The report whose text is shown.</param>
    /// <param name="crashLogPath">Full path of the crash log to attach by hand.</param>
    /// <returns><see langword="true"/> when the user chose to open the page.</returns>
    public static async Task<bool> ShowAsync(FrameworkElement root, IssueReport report, string? crashLogPath)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            Title = UiText.Get("reportIssue.title"),
            Content = new TextBlock { Text = report.ConfirmText(crashLogPath), TextWrapping = TextWrapping.Wrap, MaxWidth = 460, IsTextSelectionEnabled = true },
            PrimaryButtonText = UiText.Get("reportIssue.open"),
            CloseButtonText = UiText.Get("dialog.cancel"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = root.ActualTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
