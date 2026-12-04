using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;
using Windows.System;
using Windows.UI.Core;

namespace Squill.App.WinUI.Views;

/// <summary>The commit dialog: a check list of the changed files, a message box and <c>Commit</c> / <c>Cancel</c>. <c>Enter</c> adds a line to the message, <c>Ctrl+Enter</c> commits.</summary>
internal static class GitCommitDialog
{
    /// <summary>Shows the dialog and returns when it is closed.</summary>
    /// <param name="root">The XAML root of the main window.</param>
    /// <param name="vm">The commit to draw.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    public static async Task ShowAsync(XamlRoot root, GitCommitViewModel vm)
    {
        var files = new StackPanel { Spacing = 2 };
        foreach (var item in vm.Items)
        {
            var box = new CheckBox { Content = $"{item.Letter}  {item.Path}", IsChecked = item.IsChecked, MinHeight = 28 };
            box.Checked += (_, _) => item.IsChecked = true;
            box.Unchecked += (_, _) => item.IsChecked = false;
            files.Children.Add(box);
        }

        var message = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, Text = vm.Message };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        var body = new StackPanel { Spacing = 8, MinWidth = 460 };
        var filesLabel = new TextBlock { Text = UiText.Get("git.commitFiles") };
        var messageLabel = new TextBlock { Text = UiText.Get("git.commitMessage") };
        body.Children.Add(filesLabel);
        body.Children.Add(new ScrollViewer { MaxHeight = 200, Content = files });
        body.Children.Add(messageLabel);
        body.Children.Add(message);
        body.Children.Add(error);
        void Repaint()
        {
            filesLabel.Foreground = messageLabel.Foreground = Tokens.Brush(body, "SquillFg2Brush");
            error.Foreground = Tokens.Brush(body, "SquillDangerBrush");
        }

        body.Loaded += (_, _) => Repaint();
        body.ActualThemeChanged += (_, _) => Repaint();

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = UiText.Get("git.commit").TrimEnd('.'),
            Content = body,
            PrimaryButtonText = UiText.Get("git.commitDo"),
            CloseButtonText = UiText.Get("dialog.cancel"),
            DefaultButton = ContentDialogButton.None,
            IsPrimaryButtonEnabled = false,
        };

        async Task<bool> TryCommitAsync()
        {
            if (!vm.CommitCommand.CanExecute(null))
                return false;
            await vm.CommitCommand.ExecuteAsync(null);
            error.Text = vm.Error ?? "";
            error.Visibility = vm.Error is null ? Visibility.Collapsed : Visibility.Visible;
            return vm.IsDone;
        }

        message.TextChanged += (_, _) =>
        {
            vm.Message = message.Text;
            dialog.IsPrimaryButtonEnabled = vm.CommitCommand.CanExecute(null);
        };
        message.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down))
            {
                e.Handled = true;
                if (await TryCommitAsync())
                    dialog.Hide();
            }
        };
        dialog.PrimaryButtonClick += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            e.Cancel = !await TryCommitAsync();
            deferral.Complete();
        };
        await dialog.ShowAsync();
    }
}
