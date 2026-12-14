using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Platform.Files;
using Squill.Platform.Git;
using Squill.Platform.Settings;
using Squill.Presentation.Localization;
using Squill.Presentation.Workspace;

namespace Squill.Presentation.Panels;

/// <summary>The Files panel: the script folders the user added, a favorites list, and the file operations; the heads draw the trees and bind the commands.</summary>
/// <param name="settings">Holds the script folders and the favorites.</param>
/// <param name="shell">Moves items to the recycle bin and shows them in the file manager.</param>
/// <param name="workspace">Opens a script in a query tab and tells which files are open.</param>
/// <param name="dialogs">Used for the name prompts and the delete confirmation.</param>
/// <param name="defaultFolder">The folder created and added the first time the panel is used.</param>
/// <param name="git">Git support for script folders inside a working tree; <see langword="null"/> or not installed hides it.</param>
public sealed partial class FilesPanelViewModel(ISettingsStore settings, IFileShell shell, WorkspaceViewModel workspace, IDialogService dialogs, string defaultFolder, IGitClient? git = null) : ViewModelBase
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private List<string> _favoritePaths = [];

    /// <summary>Gets the script folders, in the order the user added them.</summary>
    public ObservableCollection<ScriptNode> Roots { get; } = [];

    /// <summary>Gets the pinned files and folders.</summary>
    public ObservableCollection<ScriptNode> Favorites { get; } = [];

    /// <summary>Gets the files whose name contains <see cref="Filter"/>, while a filter is typed.</summary>
    public ObservableCollection<ScriptNode> Matches { get; } = [];

    /// <summary>Gets or sets the text the file names are filtered by; empty shows the trees.</summary>
    [ObservableProperty]
    public partial string Filter { get; set; } = "";

    /// <summary>Gets whether a filter is typed and <see cref="Matches"/> replaces the trees.</summary>
    public bool HasFilter => Filter.Trim().Length > 0;

    partial void OnFilterChanged(string value)
    {
        OnPropertyChanged(nameof(HasFilter));
        RefreshMatches();
    }

    /// <summary>Reads the folders and favorites from the settings; the first time ever, creates and adds the default folder.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the panel is filled.</returns>
    [RelayCommand]
    public async Task LoadAsync(CancellationToken ct)
    {
        var current = await settings.LoadAsync(ct);
        if (current.ScriptFolders is null)
        {
            try
            {
                Directory.CreateDirectory(defaultFolder);
                current = current with { ScriptFolders = [defaultFolder] };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                current = current with { ScriptFolders = [] };
            }

            await settings.SaveAsync(current, ct);
        }

        _favoritePaths = [.. current.FavoriteScripts ?? []];
        Roots.Clear();
        foreach (var folder in current.ScriptFolders.Where(Directory.Exists))
        {
            var root = new ScriptNode(folder, true, null) { IsFavorite = IsFavoritePath(folder) };
            Roots.Add(root);
            Expand(root);
        }

        Favorites.Clear();
        foreach (var path in _favoritePaths.Where(p => File.Exists(p) || Directory.Exists(p)))
            Favorites.Add(new ScriptNode(path, Directory.Exists(path), null) { IsFavorite = true });
        RefreshMatches();
        WatchSaves();
        await RefreshGitAsync(ct);
    }

    /// <summary>Reads the children of a folder from disk the first time it is expanded.</summary>
    /// <param name="folder">The folder node.</param>
    public void Expand(ScriptNode folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!folder.IsFolder || folder.IsLoaded)
            return;
        Reload(folder);
        folder.IsExpanded = true;
    }

    private void Reload(ScriptNode folder)
    {
        folder.Children.Clear();
        var entries = ScriptTree.List(folder.Path, out var truncated);
        foreach (var (path, isFolder) in entries)
            folder.Children.Add(new ScriptNode(path, isFolder, folder) { IsFavorite = IsFavoritePath(path), GitLetter = isFolder ? null : Letter(path) });
        folder.Notice = truncated ? UiText.Format("files.tooMany", ScriptTree.MaxEntries) : null;
        folder.IsLoaded = true;
    }

    private bool IsFavoritePath(string path) => _favoritePaths.Exists(p => string.Equals(p, path, PathComparison));

    private void RefreshMatches()
    {
        Matches.Clear();
        if (!HasFilter)
            return;
        var term = Filter.Trim();
        foreach (var file in ScriptTree.AllFiles(Roots.Select(r => r.Path), ScriptTree.MaxEntries).Where(f => Path.GetFileName(f).Contains(term, StringComparison.OrdinalIgnoreCase)))
            Matches.Add(new ScriptNode(file, false, null) { IsFavorite = IsFavoritePath(file), GitLetter = Letter(file) });
    }

    private async Task UpdateSettingsAsync(Func<AppSettings, AppSettings> change)
    {
        var current = await settings.LoadAsync(CancellationToken.None);
        await settings.SaveAsync(change(current), CancellationToken.None);
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        var path = await dialogs.PromptAsync(UiText.Get("files.addFolder"), UiText.Get("files.addFolderPrompt"), null);
        if (string.IsNullOrWhiteSpace(path))
            return;
        path = Path.GetFullPath(path.Trim());
        if (!Directory.Exists(path))
        {
            await dialogs.ShowErrorAsync(UiText.Get("files.addFolder"), UiText.Format("files.notAFolder", path));
            return;
        }

        if (Roots.Any(r => string.Equals(r.Path, path, PathComparison)))
            return;
        await UpdateSettingsAsync(s => s with { ScriptFolders = [.. s.ScriptFolders ?? [], path] });
        var root = new ScriptNode(path, true, null) { IsFavorite = IsFavoritePath(path) };
        Roots.Add(root);
        Expand(root);
        RefreshMatches();
    }

    [RelayCommand]
    private async Task RemoveFolderAsync(ScriptNode? root)
    {
        if (root is null || !Roots.Remove(root))
            return;
        await UpdateSettingsAsync(s => s with { ScriptFolders = [.. (s.ScriptFolders ?? []).Where(f => !string.Equals(f, root.Path, PathComparison))] });
        RefreshMatches();
    }

    [RelayCommand]
    private async Task NewFileAsync(ScriptNode? parent)
    {
        if (await AskNewNameAsync(parent, "files.newFile", ".sql") is not { } path)
            return;
        try
        {
            await File.WriteAllTextAsync(path, "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowErrorAsync(UiText.Get("files.newFile"), UiText.Format("files.failed", Path.GetFileName(path), ex.Message));
            return;
        }

        Refresh(parent!);
    }

    [RelayCommand]
    private async Task NewFolderAsync(ScriptNode? parent)
    {
        if (await AskNewNameAsync(parent, "files.newFolder", "") is not { } path)
            return;
        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowErrorAsync(UiText.Get("files.newFolder"), UiText.Format("files.failed", Path.GetFileName(path), ex.Message));
            return;
        }

        Refresh(parent!);
    }

    [RelayCommand]
    private async Task RenameAsync(ScriptNode? node)
    {
        if (node is null || await RefuseOpenAsync(node, "files.rename"))
            return;
        var name = await dialogs.PromptAsync(UiText.Get("files.rename"), UiText.Get("files.name"), node.Name);
        if (name is null || name.Trim() == node.Name)
            return;
        var path = await ValidatePathAsync(Path.GetDirectoryName(node.Path)!, name.Trim(), node.IsFolder ? "" : ".sql", "files.rename");
        if (path is null)
            return;
        try
        {
            if (node.IsFolder)
                Directory.Move(node.Path, path);
            else
                File.Move(node.Path, path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowErrorAsync(UiText.Get("files.rename"), UiText.Format("files.failed", node.Name, ex.Message));
            return;
        }

        await UpdateSettingsAsync(s => s with
        {
            FavoriteScripts = [.. (s.FavoriteScripts ?? []).Select(f => string.Equals(f, node.Path, PathComparison) ? path : f)],
            ScriptFolders = [.. (s.ScriptFolders ?? []).Select(f => string.Equals(f, node.Path, PathComparison) ? path : f)],
        });
        await LoadAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task DeleteAsync(ScriptNode? node)
    {
        if (node is null || await RefuseOpenAsync(node, "files.delete"))
            return;
        if (!await dialogs.ConfirmAsync(UiText.Get("files.delete"), UiText.Format("files.deleteConfirm", node.Name)))
            return;
        try
        {
            shell.Trash(node.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await dialogs.ShowErrorAsync(UiText.Get("files.delete"), UiText.Format("files.failed", node.Name, ex.Message));
            return;
        }

        await UpdateSettingsAsync(s => s with { FavoriteScripts = [.. (s.FavoriteScripts ?? []).Where(f => !string.Equals(f, node.Path, PathComparison))] });
        await LoadAsync(CancellationToken.None);
    }

    [RelayCommand]
    private async Task OpenAsync(ScriptNode? node)
    {
        if (node is { IsFolder: false })
            await workspace.OpenScriptFileAsync(node.Path, CancellationToken.None);
    }

    [RelayCommand]
    private void Reveal(ScriptNode? node)
    {
        if (node is not null)
            shell.Reveal(node.Path);
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync(ScriptNode? node)
    {
        if (node is null)
            return;
        var pinned = !IsFavoritePath(node.Path);
        await UpdateSettingsAsync(s =>
        {
            var rest = (s.FavoriteScripts ?? []).Where(f => !string.Equals(f, node.Path, PathComparison));
            return s with { FavoriteScripts = [.. pinned ? rest.Append(node.Path) : rest] };
        });
        await LoadAsync(CancellationToken.None);
    }

    private void Refresh(ScriptNode folder)
    {
        Reload(folder);
        folder.IsExpanded = true;
        RefreshMatches();
    }

    private async Task<string?> AskNewNameAsync(ScriptNode? parent, string titleKey, string extension)
    {
        if (parent is not { IsFolder: true })
            return null;
        var name = await dialogs.PromptAsync(UiText.Get(titleKey), UiText.Get("files.name"), null);
        return string.IsNullOrWhiteSpace(name) ? null : await ValidatePathAsync(parent.Path, name.Trim(), extension, titleKey);
    }

    private async Task<string?> ValidatePathAsync(string folder, string name, string extension, string titleKey)
    {
        if (extension.Length > 0 && !name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            name += extension;
        if (name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            await dialogs.ShowErrorAsync(UiText.Get(titleKey), UiText.Format("files.invalidName", name));
            return null;
        }

        var path = Path.Combine(folder, name);
        if (File.Exists(path) || Directory.Exists(path))
        {
            await dialogs.ShowErrorAsync(UiText.Get(titleKey), UiText.Format("files.exists", name));
            return null;
        }

        return path;
    }

    private async Task<bool> RefuseOpenAsync(ScriptNode node, string titleKey)
    {
        var prefix = node.Path.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var open = workspace.Tabs.Any(t => t.FilePath is { } p && (string.Equals(p, node.Path, PathComparison) || (node.IsFolder && p.StartsWith(prefix, PathComparison))));
        if (open)
            await dialogs.ShowErrorAsync(UiText.Get(titleKey), UiText.Format("files.inUse", node.Name));
        return open;
    }
}
