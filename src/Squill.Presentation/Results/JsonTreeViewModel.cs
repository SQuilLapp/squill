using System.Globalization;
using System.Text;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>Whether a <see cref="JsonTreeViewModel"/> could be built.</summary>
public enum JsonTreeStatus
{
    /// <summary>The tree is ready.</summary>
    Ready,

    /// <summary>The text is not valid JSON.</summary>
    Invalid,

    /// <summary>The value is above the size limit, no tree is built.</summary>
    TooLarge,
}

/// <summary>One result of <see cref="JsonTreeViewModel.SearchAsync"/>.</summary>
/// <param name="Path">The path of the matching value, for example <c>$.features[3].id</c>.</param>
/// <param name="Preview">A short text for the matching value.</param>
/// <param name="Indexes">The child index to follow at each level from the root to the value.</param>
public sealed record JsonSearchHit(string Path, string Preview, IReadOnlyList<int> Indexes);

/// <summary>The hits of a search.</summary>
/// <param name="Hits">The matching values in document order.</param>
/// <param name="IsCapped">Whether more than <see cref="JsonTreeViewModel.MaxHits"/> values match and the list stops there.</param>
public sealed record JsonSearchResult(IReadOnlyList<JsonSearchHit> Hits, bool IsCapped);

/// <summary>
/// A JSON value as a lazy tree: the whole document is parsed once off the UI thread and nodes are created as they are
/// expanded. Dispose it when the value it shows is replaced; it holds about the UTF-8 size of the value.
/// </summary>
public sealed partial class JsonTreeViewModel : ViewModelBase, IDisposable
{
    /// <summary>The default size above which no tree is built, in UTF-8 bytes.</summary>
    public const long DefaultMaxBytes = 50L * 1024 * 1024;

    /// <summary>The most hits a search returns.</summary>
    public const int MaxHits = 1_000;

    private const int CheckInterval = 4096;

    private readonly JsonDocument? _document;

    private JsonTreeViewModel(JsonTreeStatus status, string? message, JsonDocument? document, JsonTreeNode? root)
    {
        Status = status;
        Message = message;
        _document = document;
        Root = root;
    }

    /// <summary>Raised by the copy commands; the head puts the text on the clipboard.</summary>
    public event EventHandler<string>? CopyRequested;

    /// <summary>Gets whether the tree was built.</summary>
    public JsonTreeStatus Status { get; }

    /// <summary>Gets why no tree was built, or <see langword="null"/>.</summary>
    public string? Message { get; }

    /// <summary>Gets the root value, expanded, or <see langword="null"/> when <see cref="Status"/> is not <see cref="JsonTreeStatus.Ready"/>.</summary>
    public JsonTreeNode? Root { get; }

    /// <summary>Gets or sets the node the copy commands act on.</summary>
    [ObservableProperty]
    public partial JsonTreeNode? SelectedNode { get; set; }

    /// <summary>Parses a value off the calling thread and builds the first level of its tree.</summary>
    /// <param name="json">The whole JSON text.</param>
    /// <param name="maxBytes">The size, in UTF-8 bytes, above which no tree is built.</param>
    /// <returns>The tree, or an object whose <see cref="Status"/> says why there is none.</returns>
    public static Task<JsonTreeViewModel> CreateAsync(string json, long maxBytes = DefaultMaxBytes)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Task.Run(() => Create(json, maxBytes));
    }

    private static JsonTreeViewModel Create(string json, long maxBytes)
    {
        var size = Encoding.UTF8.GetByteCount(json);
        if (size > maxBytes)
            return new JsonTreeViewModel(JsonTreeStatus.TooLarge, UiText.Format("json.tooLarge", size / 1_048_576.0), null, null);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return new JsonTreeViewModel(JsonTreeStatus.Invalid, ex.Message, null, null);
        }

        var root = new JsonTreeNode(null, "$", document.RootElement, "$") { IsExpanded = true };
        return new JsonTreeViewModel(JsonTreeStatus.Ready, null, document, root);
    }

    /// <summary>Finds the values whose key or text contains <paramref name="query"/>, ignoring case, over the whole document and not only the created nodes.</summary>
    /// <param name="query">The text to look for.</param>
    /// <param name="ct">Checked every 4,096 values.</param>
    /// <returns>At most <see cref="MaxHits"/> hits.</returns>
    public Task<JsonSearchResult> SearchAsync(string query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (_document is not { } document || query.Length == 0)
            return Task.FromResult(new JsonSearchResult([], false));
        return Task.Run(() =>
        {
            var hits = new List<JsonSearchHit>();
            var indexes = new List<int>();
            var visited = 0;
            var capped = false;
            Walk(document.RootElement, "$", null);
            return new JsonSearchResult(hits, capped);

            void Walk(JsonElement element, string path, string? key)
            {
                if (capped)
                    return;
                if (++visited % CheckInterval == 0)
                    ct.ThrowIfCancellationRequested();
                var matches = key?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                    || element.ValueKind switch
                    {
                        JsonValueKind.Object or JsonValueKind.Array => false,
                        JsonValueKind.String => element.GetString()!.Contains(query, StringComparison.OrdinalIgnoreCase),
                        _ => element.GetRawText().Contains(query, StringComparison.OrdinalIgnoreCase),
                    };
                if (matches)
                {
                    if (hits.Count == MaxHits)
                    {
                        capped = true;
                        return;
                    }

                    hits.Add(new JsonSearchHit(path, new JsonTreeNode(null, "", element, path).Preview, [.. indexes]));
                }

                var i = 0;
                if (element.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in element.EnumerateArray())
                    {
                        indexes.Add(i);
                        Walk(item, path + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", null);
                        indexes.RemoveAt(indexes.Count - 1);
                        i++;
                    }
                }
                else if (element.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in element.EnumerateObject())
                    {
                        indexes.Add(i);
                        Walk(property.Value, JsonTreeNode.ChildPath(path, property.Name), property.Name);
                        indexes.RemoveAt(indexes.Count - 1);
                        i++;
                    }
                }
            }
        }, ct);
    }

    /// <summary>Expands the path to a search hit, creating the pages that hold it, and selects its node.</summary>
    /// <param name="hit">A hit of <see cref="SearchAsync"/> on this tree.</param>
    /// <returns>The node, or <see langword="null"/> when the path cannot be followed.</returns>
    public JsonTreeNode? Reveal(JsonSearchHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        var node = Root;
        foreach (var index in hit.Indexes)
        {
            node = node?.EnsureChild(index);
            if (node is null)
                return null;
        }

        SelectedNode = node;
        return node;
    }

    /// <summary>Asks the head to copy the selected value as text.</summary>
    [RelayCommand]
    private void CopyValue() => Copy(n => n.GetValueText());

    /// <summary>Asks the head to copy the path of the selected value.</summary>
    [RelayCommand]
    private void CopyPath() => Copy(n => n.Path);

    /// <summary>Asks the head to copy the selected value and its children as JSON.</summary>
    [RelayCommand]
    private void CopySubtree() => Copy(n => n.GetSubtreeJson());

    private void Copy(Func<JsonTreeNode, string> text)
    {
        if (SelectedNode is { IsMoreRow: false } node)
            CopyRequested?.Invoke(this, text(node));
    }

    /// <summary>Releases the parsed document; the nodes must not be used afterwards.</summary>
    public void Dispose() => _document?.Dispose();
}
