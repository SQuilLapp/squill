using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Data;
using Squill.Platform.Import.DBeaver;
using Squill.Platform.Profiles;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Connections;

/// <summary>The connections of one folder.</summary>
/// <param name="Folder">Folder name, or <see langword="null"/> for connections without a folder.</param>
/// <param name="Items">The connections of the folder, ordered by name.</param>
public sealed record ConnectionGroup(string? Folder, IReadOnlyList<ConnectionProfile> Items);

/// <summary>Lists the saved connection profiles and starts creating, editing and deleting them.</summary>
/// <param name="store">Where profiles are read and deleted.</param>
/// <param name="providers">Handed to the editors for their connection test.</param>
/// <param name="dialogs">Used for the delete confirmation and handed to the editors.</param>
public sealed partial class ConnectionListViewModel(IProfileStore store, ProviderRegistry providers, IDialogService dialogs) : ViewModelBase
{
    /// <summary>Raised when the user asks to edit or create a profile; the view shows the given editor.</summary>
    public event EventHandler<ConnectionEditorViewModel>? EditRequested;

    /// <summary>Gets the saved profiles.</summary>
    public ObservableCollection<ConnectionProfile> Profiles { get; } = [];

    /// <summary>Gets <see cref="Profiles"/> grouped by folder: groups by folder name, the ungrouped one last, items by name.</summary>
    public IReadOnlyList<ConnectionGroup> Groups => [.. Profiles
        .GroupBy(p => p.Folder)
        .OrderBy(g => g.Key is null)
        .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
        .Select(g => new ConnectionGroup(g.Key, [.. g.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)]))];

    /// <summary>Gets or sets the profile the edit and delete commands act on.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    public partial ConnectionProfile? SelectedProfile { get; set; }

    private bool HasSelection() => SelectedProfile is not null;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken ct)
    {
        var profiles = await store.ListAsync(ct);
        Profiles.Clear();
        foreach (var profile in profiles)
            Profiles.Add(profile);
        OnPropertyChanged(nameof(Groups));
    }

    [RelayCommand]
    private Task NewAsync(CancellationToken ct) => RequestEditAsync(null, ct);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private Task EditAsync(CancellationToken ct) => RequestEditAsync(SelectedProfile, ct);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync(CancellationToken ct)
    {
        if (SelectedProfile is not { } profile)
            return;
        if (!await dialogs.ConfirmAsync(UiText.Get("connections.deleteTitle"), UiText.Format("connections.deleteConfirm", profile.Name)))
            return;
        await store.DeleteAsync(profile.Id, ct);
        Profiles.Remove(profile);
        OnPropertyChanged(nameof(Groups));
        SelectedProfile = null;
    }

    [RelayCommand]
    private async Task ImportDBeaverAsync(CancellationToken ct)
    {
        if (await dialogs.PickOpenFileAsync(UiText.Get("connections.importDBeaver.pick"), ["dbp", "json"]) is not { } path)
            return;
        IReadOnlyList<DBeaverImportEntry> entries;
        try
        {
            await using var file = File.OpenRead(path);
            entries = DBeaverProfileReader.Read(file, Path.GetFileName(path));
        }
        catch (DBeaverImportException e)
        {
            await dialogs.ShowErrorAsync(UiText.Get("connections.importDBeaver.errorTitle"), UiText.Format(DBeaverImportRowViewModel.CodeKeyPrefix + e.Code, ""));
            return;
        }
        catch (IOException e)
        {
            await dialogs.ShowErrorAsync(UiText.Get("connections.importDBeaver.errorTitle"), e.Message);
            return;
        }

        if (entries.Count == 0)
        {
            await dialogs.ShowErrorAsync(UiText.Get("connections.importDBeaver.title"), UiText.Get("connections.importDBeaver.empty"));
            return;
        }

        var existing = await store.ListAsync(ct);
        await dialogs.ShowDBeaverImportAsync(new DBeaverImportViewModel(entries, existing, store, LoadAsync));
    }

    private async Task RequestEditAsync(ConnectionProfile? profile, CancellationToken ct)
    {
        var editor = new ConnectionEditorViewModel(profile, store, providers, dialogs);
        await editor.LoadSecretsAsync(ct);
        editor.Saved += (_, _) => _ = LoadAsync(CancellationToken.None);
        EditRequested?.Invoke(this, editor);
    }
}
