using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Squill.Presentation.Localization;
using Squill.Presentation.Updates;

namespace Squill.App.Avalonia.Views;

/// <summary>Shows the exact text of the issue link and asks before the browser opens.</summary>
internal sealed class IssueReportWindow : Window
{
    /// <summary>Creates the window; Cancel is the default and cancel button.</summary>
    /// <param name="report">The report whose text is shown.</param>
    /// <param name="crashLogPath">Full path of the crash log to attach by hand, or <see langword="null"/>.</param>
    public IssueReportWindow(IssueReport report, string? crashLogPath)
    {
        Title = UiText.Get("reportIssue.title");
        Width = 520;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var open = new Button { Content = UiText.Get("reportIssue.open"), Classes = { "primary" } };
        var cancel = new Button { Content = UiText.Get("dialog.cancel"), IsDefault = true, IsCancel = true };
        open.Click += (_, _) => Close(true);
        cancel.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Spacing = 16,
            Margin = new Thickness(24),
            Children =
            {
                new TextBlock { Text = report.ConfirmText(crashLogPath), TextWrapping = global::Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { open, cancel } },
            },
        };
    }

    /// <summary>Shows the window over another one.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="report">The report whose text is shown.</param>
    /// <param name="crashLogPath">Full path of the crash log to attach by hand, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the user chose to open the page.</returns>
    public static async Task<bool> ShowAsync(Window owner, IssueReport report, string? crashLogPath) =>
        await new IssueReportWindow(report, crashLogPath).ShowDialog<bool>(owner);
}
