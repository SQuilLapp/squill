using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;

namespace Squill.App.Avalonia.Views;

/// <summary>The commit dialog: a check list of the changed files, a message box and Commit / Cancel. Enter adds a line to the message, Ctrl+Enter commits, Escape cancels.</summary>
internal sealed class GitCommitWindow : Window
{
    private readonly GitCommitViewModel _vm;

    /// <summary>Creates the window for a commit.</summary>
    /// <param name="vm">The commit to draw.</param>
    public GitCommitWindow(GitCommitViewModel vm)
    {
        _vm = vm;
        Title = UiText.Get("git.commit").TrimEnd('.');
        Width = 560;
        Height = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
        Background = Brush("SquillBgRaisedBrush");

        var files = new StackPanel { Spacing = 2 };
        foreach (var item in vm.Items)
        {
            var box = new CheckBox { Content = $"{item.Letter}  {item.Path}", IsChecked = item.IsChecked };
            box.IsCheckedChanged += (_, _) => item.IsChecked = box.IsChecked == true;
            files.Children.Add(box);
        }

        MessageBox = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, VerticalContentAlignment = VerticalAlignment.Top, Text = vm.Message };
        MessageBox.TextChanged += (_, _) => vm.Message = MessageBox.Text ?? "";
        ErrorText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush("SquillDangerBrush"), IsVisible = false };
        CommitButton = new Button { Content = UiText.Get("git.commitDo"), Height = 30, MinHeight = 30, IsEnabled = false, Classes = { "primary" } };
        var cancel = new Button { Content = UiText.Get("dialog.cancel"), Height = 30, MinHeight = 30 };
        CommitButton.Click += async (_, _) => await CommitAsync();
        cancel.Click += (_, _) => Close();
        vm.CommitCommand.CanExecuteChanged += (_, _) => CommitButton.IsEnabled = vm.CommitCommand.CanExecute(null);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { CommitButton, cancel } };
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(24, 20, 24, 16) };
        body.Children.Add(new TextBlock { Text = UiText.Get("git.commitFiles"), Foreground = Brush("SquillFg2Brush") });
        body.Children.Add(new ScrollViewer { MaxHeight = 200, Content = files });
        body.Children.Add(new TextBlock { Text = UiText.Get("git.commitMessage"), Foreground = Brush("SquillFg2Brush") });
        body.Children.Add(MessageBox);
        body.Children.Add(ErrorText);
        body.Children.Add(buttons);
        Content = body;

        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => MessageBox.Focus();
    }

    /// <summary>Gets the commit message box.</summary>
    public TextBox MessageBox { get; }

    /// <summary>Gets the Commit button.</summary>
    public Button CommitButton { get; }

    /// <summary>Gets the line that shows the Git error of the last attempt.</summary>
    public TextBlock ErrorText { get; }

    /// <summary>Shows the dialog over another window.</summary>
    /// <param name="owner">The window that owns the dialog.</param>
    /// <param name="vm">The commit to draw.</param>
    /// <returns>A task that completes when the dialog is closed.</returns>
    public static Task ShowAsync(Window owner, GitCommitViewModel vm) => new GitCommitWindow(vm).ShowDialog(owner);

    /// <summary>Commits through the view-model and closes the window on success; shows the Git error otherwise.</summary>
    /// <returns>A task that completes when Git returned.</returns>
    public async Task CommitAsync()
    {
        if (!_vm.CommitCommand.CanExecute(null))
            return;
        await _vm.CommitCommand.ExecuteAsync(null);
        ErrorText.Text = _vm.Error;
        ErrorText.IsVisible = _vm.Error is not null;
        if (_vm.IsDone)
            Close();
    }

    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            await CommitAsync();
        }
    }
}
