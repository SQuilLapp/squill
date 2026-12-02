using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Keymap;

/// <summary>One line of the keymap list.</summary>
/// <param name="ActionId">The action id.</param>
/// <param name="Title">The action's title in the active language.</param>
/// <param name="Shortcut">The shortcut as displayed.</param>
/// <param name="IsCustom">Whether the user changed it.</param>
/// <param name="ConflictsWith">The titles of the other actions of the same scope that use the same shortcut; empty when there is none.</param>
public sealed record KeymapRow(string ActionId, string Title, string Shortcut, bool IsCustom, IReadOnlyList<string> ConflictsWith)
{
    /// <summary>Gets a value indicating whether another action of the same scope uses this shortcut.</summary>
    public bool HasConflict => ConflictsWith.Count > 0;
}

/// <summary>The keymap settings page: a filterable list of actions with their shortcuts, recording and reset.</summary>
/// <param name="keymap">The service holding the shortcuts.</param>
public sealed partial class KeymapViewModel(KeymapService keymap) : ViewModelBase
{
    private string _filter = "";

    /// <summary>Gets or sets the head callback that waits for the next gesture the user presses; <see langword="null"/> when the user cancels.</summary>
    public Func<CancellationToken, Task<KeyGesture?>>? CaptureGesture { get; set; }

    /// <summary>Gets the rows whose title or shortcut contains <see cref="Filter"/>.</summary>
    public ObservableCollection<KeymapRow> Rows { get; } = [];

    /// <summary>Gets or sets the text rows are filtered by, case-insensitively.</summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value ?? ""))
                Refresh();
        }
    }

    /// <summary>Gets a value indicating whether the last recorded gesture was refused because it is reserved.</summary>
    [ObservableProperty]
    public partial bool ReservedRejected { get; private set; }

    /// <summary>Rebuilds <see cref="Rows"/> from the service.</summary>
    public void Refresh()
    {
        var conflicts = keymap.Conflicts();
        Rows.Clear();
        foreach (var action in KeymapService.Defaults)
        {
            var title = UiText.Get(action.TitleKey);
            var shortcut = keymap.Display(action.Id) ?? "";
            if (_filter.Length > 0
                && !title.Contains(_filter, StringComparison.OrdinalIgnoreCase)
                && !shortcut.Contains(_filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var others = conflicts.FirstOrDefault(c => c.ActionIds.Contains(action.Id))?.ActionIds
                .Where(id => id != action.Id).Select(id => UiText.Get(KeymapService.Defaults.First(a => a.Id == id).TitleKey)).ToList() ?? [];
            Rows.Add(new KeymapRow(action.Id, title, shortcut, keymap.IsCustom(action.Id), others));
        }
    }

    /// <summary>Captures the next gesture through <see cref="CaptureGesture"/> and assigns it to a row's action.</summary>
    /// <param name="row">The row to change.</param>
    /// <param name="ct">Cancellation token.</param>
    [RelayCommand]
    private async Task RecordAsync(KeymapRow row, CancellationToken ct)
    {
        ReservedRejected = false;
        if (CaptureGesture is null || await CaptureGesture(ct) is not { } gesture)
            return;
        ReservedRejected = !await keymap.SetAsync(row.ActionId, gesture, ct);
        Refresh();
    }

    /// <summary>Restores the default shortcut of a row's action.</summary>
    /// <param name="row">The row to reset.</param>
    /// <param name="ct">Cancellation token.</param>
    [RelayCommand]
    private async Task ResetAsync(KeymapRow row, CancellationToken ct)
    {
        await keymap.ResetAsync(row.ActionId, ct);
        Refresh();
    }

    /// <summary>Restores every default shortcut.</summary>
    /// <param name="ct">Cancellation token.</param>
    [RelayCommand]
    private async Task ResetAllAsync(CancellationToken ct)
    {
        await keymap.ResetAllAsync(ct);
        Refresh();
    }
}
