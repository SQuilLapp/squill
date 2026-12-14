namespace Squill.Presentation.Results;

/// <summary>Whether the cell preview shows the map of a geometry value, and which load of the shapes may still land.</summary>
public sealed class GeometryMapState
{
    private string? _source;
    private int _request;

    /// <summary>Gets a value indicating whether the map is switched on.</summary>
    public bool Show { get; private set; }

    /// <summary>Switches the map off without cancelling a load in flight (another view mode was picked).</summary>
    public void Hide() => Show = false;

    /// <summary>Switches the map on or off; the shapes are read off the UI thread, and a later change drops a late result.</summary>
    /// <param name="on"><see langword="true"/> to show the map of the current value.</param>
    /// <param name="attach">Hands the shapes to the viewer, or <see langword="null"/> to clear it.</param>
    public void Toggle(bool on, Action<GeometryPreviewViewModel?> attach)
    {
        ArgumentNullException.ThrowIfNull(attach);
        Show = on;
        var request = ++_request;
        if (on && _source is { } source)
        {
            _ = Load();

            async Task Load()
            {
                var shapes = await GeometryPreviewViewModel.CreateAsync(new KeyValuePair<string, string>[] { new("1", source) });
                if (request == _request && Show)
                {
                    attach(shapes);
                }
            }
        }
        else
        {
            attach(null);
        }
    }

    /// <summary>Follows the value on screen: a new value, or one that is no geometry, switches the map off.</summary>
    /// <param name="source">The text of the value, or <see langword="null"/> for none.</param>
    /// <param name="canMap">Whether <paramref name="source"/> is a geometry.</param>
    /// <param name="attach">Hands the shapes to the viewer, or <see langword="null"/> to clear it.</param>
    /// <returns><see langword="true"/> when the map is to be drawn.</returns>
    public bool Follow(string? source, bool canMap, Action<GeometryPreviewViewModel?> attach)
    {
        ArgumentNullException.ThrowIfNull(attach);
        if (!canMap || !string.Equals(source, _source, StringComparison.Ordinal))
        {
            if (Show)
            {
                Show = false;
                _request++;
                attach(null);
            }

            _source = canMap ? source : null;
        }

        return Show && canMap;
    }
}
