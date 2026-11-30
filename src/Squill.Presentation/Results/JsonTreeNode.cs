using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Results;

/// <summary>The kind of a JSON value shown as a tree node.</summary>
public enum JsonTreeNodeKind
{
    /// <summary>A JSON object.</summary>
    ObjectValue,

    /// <summary>A JSON array.</summary>
    ArrayValue,

    /// <summary>A JSON string.</summary>
    StringValue,

    /// <summary>A JSON number.</summary>
    NumberValue,

    /// <summary>A JSON <c>true</c> or <c>false</c>.</summary>
    BoolValue,

    /// <summary>The JSON <c>null</c>.</summary>
    NullValue,

    /// <summary>The "show more" row at the end of a long list of children.</summary>
    More,
}

/// <summary>
/// One value of a <see cref="JsonTreeViewModel"/>. Its children are created when it is first expanded, 500 at a time,
/// so a huge array costs nothing until it is opened.
/// </summary>
public sealed partial class JsonTreeNode : ObservableObject
{
    /// <summary>The number of children created by the first expansion and by each "show more" row.</summary>
    public const int PageSize = 500;

    private const int MaxPreviewChars = 200;

    private readonly JsonTreeNode? _parent;
    private readonly JsonElement _element;
    private JsonElement.ObjectEnumerator _properties;
    private int _created;
    private JsonTreeNode? _more;

    internal JsonTreeNode(JsonTreeNode? parent, string key, JsonElement element, string path)
    {
        _parent = parent;
        _element = element;
        Key = key;
        Path = path;
        Kind = element.ValueKind switch
        {
            JsonValueKind.Object => JsonTreeNodeKind.ObjectValue,
            JsonValueKind.Array => JsonTreeNodeKind.ArrayValue,
            JsonValueKind.String => JsonTreeNodeKind.StringValue,
            JsonValueKind.Number => JsonTreeNodeKind.NumberValue,
            JsonValueKind.True or JsonValueKind.False => JsonTreeNodeKind.BoolValue,
            _ => JsonTreeNodeKind.NullValue,
        };
        ChildCount = Kind switch
        {
            JsonTreeNodeKind.ObjectValue => element.GetPropertyCount(),
            JsonTreeNodeKind.ArrayValue => element.GetArrayLength(),
            _ => 0,
        };
        Preview = Kind switch
        {
            JsonTreeNodeKind.ObjectValue => "{" + ChildCount.ToString(CultureInfo.InvariantCulture) + "}",
            JsonTreeNodeKind.ArrayValue => "[" + ChildCount.ToString(CultureInfo.InvariantCulture) + "]",
            JsonTreeNodeKind.StringValue => PreviewString(element),
            _ => element.GetRawText(),
        };
    }

    // The "show more" row of parent.
    private JsonTreeNode(JsonTreeNode parent)
    {
        _parent = parent;
        Kind = JsonTreeNodeKind.More;
        Key = "";
        Path = parent.Path;
        Preview = "";
    }

    /// <summary>Gets the object key, the array index in brackets, or <c>$</c> for the root.</summary>
    public string Key { get; }

    /// <summary>Gets the kind of the value.</summary>
    public JsonTreeNodeKind Kind { get; }

    /// <summary>Gets a short text for the value: <c>{12}</c> or <c>[3]</c> for a container, the value itself (a string cut to 200 characters) otherwise.</summary>
    public string Preview { get; }

    /// <summary>Gets the path of the value, for example <c>$.features[3].geometry.type</c>.</summary>
    public string Path { get; }

    /// <summary>Gets the number of properties or items of an object or array, 0 for another kind.</summary>
    public int ChildCount { get; }

    /// <summary>Gets whether the node has children, created or not.</summary>
    public bool HasChildren => ChildCount > 0;

    /// <summary>Gets whether the node is the "show more" row.</summary>
    public bool IsMoreRow => Kind == JsonTreeNodeKind.More;

    /// <summary>Gets the text of the "show more" row, or an empty text for another node.</summary>
    public string MoreText => IsMoreRow ? UiText.Format("json.showMore", Math.Min(PageSize, _parent!.ChildCount - _parent._created)) : "";

    /// <summary>Gets the children created so far, with a "show more" row last when some are left; empty until the node is first expanded.</summary>
    public ObservableCollection<JsonTreeNode> Children { get; } = [];

    /// <summary>Gets or sets whether the node is open; opening it the first time creates its first children.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    /// <summary>Gets the number of real children created so far (not counting the "show more" row).</summary>
    public int CreatedCount => _created;

    partial void OnIsExpandedChanged(bool value)
    {
        if (value && _created == 0)
            Page();
    }

    /// <summary>Creates the next page of children; on the "show more" row, pages its parent.</summary>
    [RelayCommand]
    public void ShowMore()
    {
        if (IsMoreRow)
            _parent!.Page();
        else
            Page();
    }

    /// <summary>Gets the value as text: a string without its quotes, anything else as JSON.</summary>
    /// <returns>The text copied by "copy value".</returns>
    public string GetValueText() => Kind == JsonTreeNodeKind.StringValue ? _element.GetString()! : GetSubtreeJson();

    /// <summary>Gets the value, with its children, as JSON.</summary>
    /// <returns>The text copied by "copy subtree as JSON".</returns>
    public string GetSubtreeJson() => IsMoreRow ? "" : _element.GetRawText();

    // Makes sure the child at index exists, paging as many times as needed.
    internal JsonTreeNode? EnsureChild(int index)
    {
        IsExpanded = true;
        while (_created <= index && _created < ChildCount)
            Page();
        return index < _created ? Children[index] : null;
    }

    private void Page()
    {
        if (_more is not null)
        {
            Children.Remove(_more);
            _more = null;
        }

        var end = Math.Min(ChildCount, _created + PageSize);
        if (Kind == JsonTreeNodeKind.ArrayValue)
        {
            for (var i = _created; i < end; i++)
            {
                var index = "[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                Children.Add(new JsonTreeNode(this, index, _element[i], Path + index));
            }
        }
        else if (Kind == JsonTreeNodeKind.ObjectValue)
        {
            if (_created == 0)
                _properties = _element.EnumerateObject();
            for (var i = _created; i < end && _properties.MoveNext(); i++)
            {
                var name = _properties.Current.Name;
                Children.Add(new JsonTreeNode(this, name, _properties.Current.Value, ChildPath(Path, name)));
            }
        }

        _created = end;
        if (_created < ChildCount)
            Children.Add(_more = new JsonTreeNode(this));
        OnPropertyChanged(nameof(CreatedCount));
    }

    /// <summary>Appends an object key to a path: <c>.key</c>, or a quoted bracket form when the key is not a plain identifier.</summary>
    /// <param name="parent">The path of the object.</param>
    /// <param name="key">The property name.</param>
    /// <returns>The path of the property.</returns>
    internal static string ChildPath(string parent, string key)
    {
        var plain = key.Length > 0 && !char.IsAsciiDigit(key[0]) && key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        return plain ? parent + "." + key : parent + "['" + key.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal) + "']";
    }

    private static string PreviewString(JsonElement element)
    {
        var text = element.GetString()!;
        return text.Length <= MaxPreviewChars ? "\"" + text + "\"" : "\"" + text[..MaxPreviewChars] + "\"…";
    }
}
