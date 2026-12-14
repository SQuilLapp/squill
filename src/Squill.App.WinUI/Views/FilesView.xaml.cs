using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;
using Windows.Foundation;

namespace Squill.App.WinUI.Views;

/// <summary>The Files panel: favorites, the script folder trees and a filter box over <see cref="FilesPanelViewModel"/>; the context menu is built in code.</summary>
public sealed partial class FilesView : UserControl
{
    private FilesPanelViewModel? _files;
    private bool _rebuildQueued;
    private bool _loaded;

    /// <summary>Creates the empty panel.</summary>
    public FilesView()
    {
        InitializeComponent();
        TitleText.Text = UiText.Get("files.title");
        FavoritesTitle.Text = UiText.Get("files.favorites");
        Filter.PlaceholderText = UiText.Get("files.filter");
        ToolTipService.SetToolTip(AddFolderButton, UiText.Get("files.addFolder"));
        ActualThemeChanged += (_, _) => QueueRebuild();
        GotFocus += (_, _) => _files?.RefreshGitCommand.Execute(null);
    }

    /// <summary>Gets the text of a Git status letter (empty when clean).</summary>
    /// <param name="letter">The status letter, or <c>'\0'</c> for none.</param>
    /// <returns>The letter as text.</returns>
    public static string LetterText(char letter) => letter == '\0' ? "" : letter.ToString();

    /// <summary>Gets the token brush of a Git status letter: modified accent, added success, deleted danger, untracked muted.</summary>
    /// <param name="letter">The status letter, or <c>'\0'</c> for none.</param>
    /// <returns>The brush.</returns>
    public static Microsoft.UI.Xaml.Media.Brush LetterBrush(char letter) =>
        Tokens.Brush(letter switch { 'M' => "SquillAccentTextBrush", 'A' => "SquillSuccessBrush", 'D' => "SquillDangerBrush", _ => "SquillFg3Brush" });

    /// <summary>Shows the file icon of a row that is not a folder.</summary>
    /// <param name="isFolder">Whether the row is a folder.</param>
    /// <returns>Visible for a file.</returns>
    public static Visibility ShowFile(bool isFolder) => ExplorerGlyphs.Show(!isFolder);

    /// <summary>Connects the view to the panel view-model; the folders are read when the panel is first shown, so the default folder is not created at startup.</summary>
    /// <param name="files">The Files panel view-model.</param>
    public void Attach(FilesPanelViewModel files)
    {
        _files = files;
        Tree.ItemsSource = files.Roots;
        files.Favorites.CollectionChanged += (_, _) => QueueRebuild();
        files.Matches.CollectionChanged += (_, _) => QueueRebuild();
        files.PropertyChanged += OnFilesChanged;
    }

    /// <summary>Reads the folders from disk the first time the panel is shown; later changes come from the panel's own commands.</summary>
    public void Reload()
    {
        // shortcut: files changed outside the app show after a restart, add a refresh button when it matters; reloading on every show collapsed the tree. Known limit: a favorite toggle or rename reloads the roots, which then show collapsed (the arrow expands them).
        if (_loaded)
            return;
        _loaded = true;
        _files?.LoadCommand.Execute(null);
    }

    private void OnFilesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilesPanelViewModel.HasFilter))
            QueueRebuild();
        else if (e.PropertyName == nameof(FilesPanelViewModel.PendingCommit) && _files?.PendingCommit is { } commit)
            _ = ShowCommitAsync(commit);
    }

    // A reload clears and refills the lists: rebuild once, after the burst.
    private void QueueRebuild()
    {
        if (_rebuildQueued)
            return;
        _rebuildQueued = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _rebuildQueued = false;
            Rebuild();
        });
    }

    private void Rebuild()
    {
        if (_files is not { } files)
            return;
        var filtered = files.HasFilter;
        Tree.Visibility = ExplorerGlyphs.Show(!filtered);
        MatchesScroll.Visibility = ExplorerGlyphs.Show(filtered);
        FavoritesHost.Visibility = ExplorerGlyphs.Show(files.Favorites.Count > 0 && !filtered);
        FavoritesList.Children.Clear();
        foreach (var favorite in files.Favorites)
            FavoritesList.Children.Add(Row(favorite));
        MatchesList.Children.Clear();
        foreach (var match in files.Matches)
            MatchesList.Children.Add(Row(match));
    }

    private async Task ShowCommitAsync(GitCommitViewModel commit)
    {
        if (XamlRoot is { } root)
            await GitCommitDialog.ShowAsync(root, commit);
        if (_files is not null)
            _files.PendingCommit = null;
    }

    private void OnAddFolderClicked(object sender, RoutedEventArgs e) => _files?.AddFolderCommand.Execute(null);

    private void OnFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (_files is not null)
            _files.Filter = Filter.Text;
    }

    private void OnExpanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Item is ScriptNode { IsFolder: true } folder)
            _files?.Expand(folder);
    }

    private static ScriptNode? NodeOf(object sender) => sender is FrameworkElement fe ? (fe.Tag ?? fe.DataContext) as ScriptNode : null;

    // Favorites and filter matches are plain rows; a row carries its node in Tag.
    private StackPanel Row(ScriptNode node)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 3, 0, 3), Tag = node, Background = Tokens.Brush("SquillBgSurfaceBrush") };
        var stroke = Tokens.Brush(node.IsFolder ? "SquillAccentTextBrush" : "SquillFg2Brush");
        row.Children.Add(Icons.Create(node.IsFolder ? "SquillIconFolder" : "SquillIconFormat", 14, stroke));
        var text = Tokens.Brush("SquillFgBrush");
        row.Children.Add(new TextBlock { Text = node.Name, Foreground = text, VerticalAlignment = VerticalAlignment.Center });
        var mark = new TextBlock { FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        void ShowMark()
        {
            mark.Text = LetterText(node.GitMark);
            mark.Foreground = LetterBrush(node.GitMark);
        }

        ShowMark();
        node.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScriptNode.GitMark))
                DispatcherQueue.TryEnqueue(ShowMark);
        };
        row.Children.Add(mark);
        row.DoubleTapped += OnRowDoubleTapped;
        row.ContextRequested += OnRowContextRequested;
        return row;
    }

    private void OnRowDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (NodeOf(sender) is { IsFolder: false } node)
        {
            e.Handled = true;
            _files?.OpenCommand.Execute(node);
        }
    }

    private void OnRowContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (NodeOf(sender) is not { } node || _files is not { } files)
            return;
        var menu = new MenuFlyout();
        if (!node.IsFolder)
            menu.Items.Add(Item(UiText.Get("file.openTitle"), () => files.OpenCommand.Execute(node)));
        else
        {
            menu.Items.Add(Item(UiText.Get("files.newFile"), () => files.NewFileCommand.Execute(node)));
            menu.Items.Add(Item(UiText.Get("files.newFolder"), () => files.NewFolderCommand.Execute(node)));
        }

        if (files.IsGitAvailable && !node.IsFolder)
            menu.Items.Add(Item(UiText.Get("git.compare"), () => files.CompareWithHeadCommand.Execute(node)));
        if (files.IsGitAvailable)
            menu.Items.Add(Item(UiText.Get("git.commit"), () => files.CommitCommand.Execute(node)));
        menu.Items.Add(Item(UiText.Get(node.IsFavorite ? "files.unfavorite" : "files.favorite"), () => files.ToggleFavoriteCommand.Execute(node)));
        menu.Items.Add(Item(UiText.Get("files.rename"), () => files.RenameCommand.Execute(node)));
        menu.Items.Add(Item(UiText.Get("files.delete"), () => files.DeleteCommand.Execute(node)));
        menu.Items.Add(Item(UiText.Get("files.reveal"), () => files.RevealCommand.Execute(node)));
        if (files.Roots.Contains(node))
            menu.Items.Add(Item(UiText.Get("files.removeFolder"), () => files.RemoveFolderCommand.Execute(node)));
        var anchor = (FrameworkElement)sender;
        e.TryGetPosition(anchor, out var point);
        menu.ShowAt(anchor, new Point(point.X, point.Y));
        e.Handled = true;
    }

    private static MenuFlyoutItem Item(string text, Action action)
    {
        var item = new MenuFlyoutItem { Text = text };
        item.Click += (_, _) => action();
        return item;
    }
}
