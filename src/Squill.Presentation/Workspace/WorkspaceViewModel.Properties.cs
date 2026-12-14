using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Squill.Presentation.Workspace;

public sealed partial class WorkspaceViewModel
{
    /// <summary>Gets whether the user closed the right-hand properties panel to its icon rail; saved in the settings.</summary>
    [ObservableProperty]
    public partial bool IsPropertiesPanelClosed { get; private set; }

    /// <summary>Closes the properties panel to its rail, or opens it again, and saves the choice.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the choice is saved.</returns>
    [RelayCommand]
    private async Task TogglePropertiesPanelAsync(CancellationToken ct)
    {
        var closed = !IsPropertiesPanelClosed;
        IsPropertiesPanelClosed = closed;
        await _settings.SaveAsync((await _settings.LoadAsync(ct)) with { PropertiesPanelClosed = closed }, ct);
    }
}
