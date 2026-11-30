using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;

namespace Squill.App.Avalonia.Views;

/// <summary>The Files panel: favorites, the script folder trees and a filter box over <see cref="FilesPanelViewModel"/>; the context menu is filled in code.</summary>
public sealed partial class FilesView : UserControl
{
    private FilesPanelViewModel? _files;
    private bool _loaded;

    /// <summary>Creates the empty panel.</summary>
    public FilesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as FilesPanelViewModel);
        Tree.AddHandler(TreeViewItem.ExpandedEvent, OnItemExpanded);
    }

    /// <summary>Reads the folders from disk the first time the panel is shown, so the default folder is not created at startup.</summary>
    public void Reload()
    {
        if (_loaded)
            return;
        _loaded = true;
        _files?.LoadCommand.Execute(null);
    }

    private void Attach(FilesPanelViewModel? files)
    {
        if (_files is not null)
        {
            _files.Favorites.CollectionChanged -= OnListsChanged;
            _files.PropertyChanged -= OnFilesChanged;
        }

        _files = files;
        if (files is null)
            return;
        files.Favorites.CollectionChanged += OnListsChanged;
        files.PropertyChanged += OnFilesChanged;
        UpdateVisibility();
    }

    private void OnListsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateVisibility();

    private void OnFilesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FilesPanelViewModel.HasFilter))
            UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        if (_files is not { } files)
            return;
        Tree.IsVisible = !files.HasFilter;
        MatchesList.IsVisible = files.HasFilter;
        FavoritesHost.IsVisible = files.Favorites.Count > 0 && !files.HasFilter;
    }

    // A folder row only shows an arrow once it has children: when a folder opens, its sub-folders are read one level ahead.
    // shortcut: one directory listing per sub-folder when its parent opens; replace by a placeholder child if huge trees get slow.
    private void OnItemExpanded(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not Control { DataContext: ScriptNode { IsFolder: true } folder } || _files is not { } files)
            return;
        foreach (var child in folder.Children.Where(c => c.IsFolder && !c.IsLoaded).ToList())
        {
            files.Expand(child);
            child.IsExpanded = false;
        }
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as Control)?.DataContext is ScriptNode { IsFolder: false } node)
        {
            e.Handled = true;
            _files?.OpenCommand.Execute(node);
        }
    }

    /// <summary>Fills a row's context menu for its node; the menu inherits the node as its data context.</summary>
    /// <param name="sender">The context menu.</param>
    /// <param name="e">The event data.</param>
    internal void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        if (sender is not ContextMenu { DataContext: ScriptNode node } menu || _files is not { } files)
            return;
        menu.Items.Clear();
        if (!node.IsFolder)
            Add(menu, "file.openTitle", () => files.OpenCommand.Execute(node));
        else
        {
            Add(menu, "files.newFile", () => files.NewFileCommand.Execute(node));
            Add(menu, "files.newFolder", () => files.NewFolderCommand.Execute(node));
        }

        Add(menu, node.IsFavorite ? "files.unfavorite" : "files.favorite", () => files.ToggleFavoriteCommand.Execute(node));
        Add(menu, "files.rename", () => files.RenameCommand.Execute(node));
        Add(menu, "files.delete", () => files.DeleteCommand.Execute(node));
        Add(menu, "files.reveal", () => files.RevealCommand.Execute(node));
        if (files.Roots.Contains(node))
            Add(menu, "files.removeFolder", () => files.RemoveFolderCommand.Execute(node));
    }

    private static void Add(ContextMenu menu, string key, Action action)
    {
        var item = new MenuItem { Header = UiText.Get(key) };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }
}
