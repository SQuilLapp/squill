using CommunityToolkit.Mvvm.ComponentModel;

namespace Squill.Presentation.Assistant;

/// <summary>The assistant panel shared by every query tab of a workspace: whether it is open and how wide. Session only, nothing is saved.</summary>
public sealed partial class AssistantPanelState : ObservableObject
{
    /// <summary>The narrowest panel, in pixels.</summary>
    public const double MinWidth = 300;

    /// <summary>The widest panel, in pixels.</summary>
    public const double MaxWidth = 640;

    private double _width = 380;

    /// <summary>Gets or sets whether the panel is shown; it starts closed.</summary>
    [ObservableProperty]
    public partial bool IsOpen { get; set; }

    /// <summary>Gets or sets the panel width in pixels, forced into <see cref="MinWidth"/> ... <see cref="MaxWidth"/>.</summary>
    public double Width
    {
        get => _width;
        set => SetProperty(ref _width, Math.Clamp(value, MinWidth, MaxWidth));
    }
}
