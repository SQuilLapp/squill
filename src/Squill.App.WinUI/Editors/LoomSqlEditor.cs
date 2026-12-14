#if SQUILL_LOOMEDITOR
using System.Diagnostics;
using LoomEditor.Core.Languages.Features;
using LoomEditor.Core.Markers;
using LoomEditor.Core.Model;
using LoomEditor.Core.Text;
using LoomEditor.Themes;
using LoomEditor.View.Decorations;
using Microsoft.UI.Dispatching;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Squill.App;
using Squill.Core;
using Squill.Presentation.Editor;
using Squill.Sql.Analysis;
using Squill.Sql.Completion;
using Squill.Sql.Highlighting;
using Squill.Sql.Statements;
using LoomControl = global::LoomEditor.WinUI.Controls.LoomEditor;
using LoomCompletionItem = LoomEditor.Core.Languages.Features.CompletionItem;
using LoomPosition = LoomEditor.Core.Text.Position;
using LoomRange = LoomEditor.Core.Text.Range;
using LoomSelection = LoomEditor.Core.Text.Selection;
using SqlCompletionItem = Squill.Sql.Completion.CompletionItem;
using SqlCompletionKind = Squill.Sql.Completion.CompletionKind;

namespace Squill.App.WinUI.Editors;

/// <summary>
/// <see cref="ISqlEditor"/> over the LoomEditor control. LoomEditor has no SQL grammar and no public way to register one
/// (docs/poc/editor.md), so highlighting comes from <see cref="SqlHighlighter"/> and is drawn as decorations; completion,
/// hover and diagnostics use LoomEditor's provider and marker extension points.
/// </summary>
public sealed class LoomSqlEditor : ISqlEditor, IEditorControl
{
    private const string LanguageId = "sql";

    // LoomEditor has no "sql" language, so the model of an unknown id is plain text and only providers registered for that id are asked.
    private const string ModelLanguageId = "plaintext";
    private const string MarkerOwner = "squill";
    private const int WindowPadding = 150;
    private const double ErrorIconSize = 14;
    private const string UsageClass = "squill-usage";
    private const string BookmarkClass = "squill-bookmark";
    private const string BookmarkBarClass = "squill-bookmark-bar";

    // Decorations cost O(total) per change: a very common name in a huge script is capped.
    private const int MaxUsageHighlights = 1000;

    private static readonly Dictionary<HighlightKind, EditorDecorationOptions> KindOptions = RegisterStyles();

    private readonly LoomControl _editor = new() { LanguageId = LanguageId, DocumentUri = "squill://query" };
    private readonly DecorationsCollection _highlight;
    private readonly DecorationsCollection _usages;
    private readonly DecorationsCollection _bookmarks;
    private readonly Grid _host = new();
    private readonly Canvas _icons = new();
    private IReadOnlyList<(int Line, string Message)> _errors = [];
    private readonly DispatcherQueueTimer _debounce;
    private readonly LoomSqlProviders _providers;
    private DatabaseDialect _dialect;
    private IReadOnlyList<HighlightSpan>? _spans;
    private int _windowFirst;
    private int _windowLast;
    private int _generation;

    /// <summary>Initializes a new instance of the <see cref="LoomSqlEditor"/> class with an empty script.</summary>
    public LoomSqlEditor()
    {
        _highlight = _editor.CreateDecorationsCollection();
        _usages = _editor.CreateDecorationsCollection();
        _bookmarks = _editor.CreateDecorationsCollection();
        _host.Children.Add(_editor);
        _host.Children.Add(_icons);
        _providers = new LoomSqlProviders(() => _dialect);
        _editor.LanguageFeatures.CompletionProviders.Register(LanguageId, _providers);
        _editor.LanguageFeatures.CompletionProviders.Register(ModelLanguageId, _providers);
        _editor.LanguageFeatures.HoverProviders.Register(ModelLanguageId, _providers);
        _editor.LanguageFeatures.HoverProviders.Register(LanguageId, _providers);
        _debounce = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _debounce.Interval = TimeSpan.FromMilliseconds(120);
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) => _ = HighlightAsync(_generation);
        _editor.Model.ContentChanged += (_, _) =>
        {
            _generation++;
            _spans = null;
            _debounce.Stop();
            _debounce.Start();
            TextChanged?.Invoke(this, EventArgs.Empty);
        };
        _editor.ScrollChanged += (_, _) => OnViewportChanged();
        _editor.Loaded += (_, _) => ApplyTheme();
        _editor.ActualThemeChanged += (_, _) =>
        {
            ApplyTheme();
            PlaceErrorIcons();
        };
        _editor.LayoutChanged += (_, _) => OnViewportChanged();
        _editor.SelectionChanged += (_, _) => CaretChanged?.Invoke(this, EventArgs.Empty);

        // LoomEditor exposes no pointer-to-offset API: its own handler moves the caret to the click first, then the request reads the caret.
        _editor.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnPointerPressed), true);
    }

    /// <summary>Raised after a Ctrl+click in the text, with the caret already on the clicked position.</summary>
    public event EventHandler? DefinitionRequested;

    private void OnPointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (ctrl && e.GetCurrentPoint(_editor).Properties.IsLeftButtonPressed)
        {
            _editor.DispatcherQueue.TryEnqueue(() => DefinitionRequested?.Invoke(this, EventArgs.Empty));
        }
    }

    /// <inheritdoc />
    public void SetHighlights(IReadOnlyList<TextRange> ranges)
    {
        var model = _editor.Model;
        var length = model.GetValueLength(EndOfLinePreference.LF);
        var options = UsageOptions;
        _usages.Set(ranges
            .Take(MaxUsageHighlights)
            .Where(r => r.Start >= 0 && r.End <= length)
            .Select(r => new EditorDecoration(new LoomRange(model.GetPositionAt(r.Start), model.GetPositionAt(r.End)), options))
            .ToList());
    }

    /// <inheritdoc />
    public void SetBookmarks(IReadOnlyList<int> lines)
    {
        var count = _editor.Model.LineCount;
        _bookmarks.Set(lines
            .Where(l => l >= 1 && l <= count)
            .Select(l => new EditorDecoration(new LoomRange(new LoomPosition(l, 1), new LoomPosition(l, 1)), BookmarkOptions))
            .ToList());
    }

    // LoomEditor has no glyph-margin icon API: a bookmark is a whole-line tint plus an accent bar in the strip between the line numbers and the text.
    private static readonly EditorDecorationOptions BookmarkOptions = RegisterBookmarkStyle();

    private static EditorDecorationOptions RegisterBookmarkStyle()
    {
        CustomDecorationStyles.Register(BookmarkClass, new CustomDecorationStyle
        {
            DarkBackground = new ThemeColor(0x29, 0x94, 0x88, 0xF5),
            Background = new ThemeColor(0x1F, 0x5B, 0x4C, 0xD6),
        });
        CustomDecorationStyles.Register(BookmarkBarClass, new CustomDecorationStyle
        {
            DarkBackground = new ThemeColor(0xFF, 0x94, 0x88, 0xF5),
            Background = new ThemeColor(0xFF, 0x5B, 0x4C, 0xD6),
        });
        return new EditorDecorationOptions { ClassName = BookmarkClass, IsWholeLine = true, LinesDecorationsClassName = BookmarkBarClass };
    }

    // The accent-soft and accent-line tokens of SquillTokens.xaml (dark and light), as the editor wants one color per theme.
    private static readonly EditorDecorationOptions UsageOptions = RegisterUsageStyle();

    private static EditorDecorationOptions RegisterUsageStyle()
    {
        CustomDecorationStyles.Register(UsageClass, new CustomDecorationStyle
        {
            DarkBackground = new ThemeColor(0x29, 0x94, 0x88, 0xF5),
            DarkBorder = new ThemeColor(0x80, 0x94, 0x88, 0xF5),
            Background = new ThemeColor(0x1F, 0x5B, 0x4C, 0xD6),
            Border = new ThemeColor(0x73, 0x5B, 0x4C, 0xD6),
        });
        return new EditorDecorationOptions { ClassName = UsageClass };
    }

    // The editor draws dark unless told otherwise; the effective theme of the element is the one the user chose (or the system one).
    private void ApplyTheme() => _editor.Theme = _editor.ActualTheme == ElementTheme.Light ? EditorTheme.Light : EditorTheme.Dark;

    /// <summary>Gets the element to place in a view.</summary>
    public FrameworkElement Control => _host;

    /// <inheritdoc />
    public bool IsReadOnly
    {
        set => _editor.IsReadOnly = value;
    }

    /// <summary>Gets how long the last completion request took, from the call to the adapter to the mapped items, in milliseconds.</summary>
    public double LastCompletionMs => _providers.LastCompletionMs;

    /// <summary>Raised on the UI thread when the highlighting of the current text is fully applied.</summary>
    public event EventHandler? HighlightApplied;

    /// <inheritdoc />
    public string Text
    {
        get => _editor.Model.GetValue(EndOfLinePreference.LF);
        set => _editor.ResetText(value?.ReplaceLineEndings("\n") ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <inheritdoc />
    public int CaretOffset
    {
        get => _editor.Model.GetOffsetAt(_editor.Selections[0].Position);
        set => Selection = new TextRange(value, 0);
    }

    /// <inheritdoc />
    public TextRange Selection
    {
        get
        {
            var range = _editor.Selections[0].Range;
            var start = _editor.Model.GetOffsetAt(range.Start);
            return new TextRange(start, _editor.Model.GetOffsetAt(range.End) - start);
        }

        set
        {
            var model = _editor.Model;
            var length = model.GetValueLength(EndOfLinePreference.LF);
            var start = Math.Clamp(value.Start, 0, length);
            var end = Math.Clamp(value.End, start, length);
            _editor.SetSelections((LoomSelection[])[new LoomSelection(model.GetPositionAt(start), model.GetPositionAt(end))]);
        }
    }

    /// <inheritdoc />
    public event EventHandler? TextChanged;

    /// <inheritdoc />
    public event EventHandler? CaretChanged;

    /// <inheritdoc />
    public void SetDialect(DatabaseDialect d)
    {
        _dialect = d;
        _generation++;
        _ = HighlightAsync(_generation);
    }

    /// <inheritdoc />
    public void SetDiagnostics(IReadOnlyList<SqlDiagnostic> diagnostics)
    {
        var model = _editor.Model;
        var markers = diagnostics.Select(d =>
        {
            var start = model.GetPositionAt(d.Range.Start);
            var end = model.GetPositionAt(d.Range.End);
            return new MarkerData(
                d.Severity switch
                {
                    DiagnosticSeverity.Error => MarkerSeverity.Error,
                    DiagnosticSeverity.Warning => MarkerSeverity.Warning,
                    _ => MarkerSeverity.Info,
                },
                d.Message,
                start.LineNumber,
                start.Column,
                end.LineNumber,
                end.Column,
                d.Code);
        }).ToArray();
        _editor.Markers.Change(MarkerOwner, markers);
        _errors = markers
            .Where(m => m.Severity == MarkerSeverity.Error)
            .GroupBy(m => m.StartLineNumber)
            .Select(g => (Line: g.Key, Message: g.First().Message))
            .ToList();
        PlaceErrorIcons();
    }

    /// <inheritdoc />
    public void SetCompletionProvider(ISqlCompletionProvider provider) => _providers.Completion = provider;

    /// <inheritdoc />
    public void SetHoverProvider(Func<SqlRequest, HoverInfo?> provider) => _providers.Hover = provider;

    /// <inheritdoc />
    public void FocusEditor() => _editor.Focus(FocusState.Programmatic);

    /// <summary>Closes the completion popup; a run leaves it open otherwise, because the editor keeps the focus and never raises its hide.</summary>
    public void HideSuggest() => _editor.Commands.Execute("hideSuggestWidget");

    /// <summary>Scrolls so that a line is at the top of the viewport.</summary>
    /// <param name="line">The 1-based line number.</param>
    public void ScrollToLine(int line) => _editor.ScrollTop = Math.Max(line - 1, 0) * _editor.LineHeight;

    /// <summary>Requests completion at the caret through the same adapter the suggest widget uses.</summary>
    /// <returns>The number of items returned.</returns>
    public async Task<int> RequestCompletionAsync()
    {
        var list = await _providers.ProvideCompletionItemsAsync(
            _editor.Model, _editor.Selections[0].Position, new CompletionContext(CompletionTriggerKind.Invoke), CancellationToken.None);
        return list?.Suggestions.Count ?? 0;
    }

    private static Dictionary<HighlightKind, EditorDecorationOptions> RegisterStyles()
    {
        (HighlightKind Kind, int Light, int Dark)[] palette =
        [
            (HighlightKind.Keyword, 0x0000FF, 0x569CD6),
            (HighlightKind.StringLiteral, 0xA31515, 0xCE9178),
            (HighlightKind.QuotedIdentifier, 0x267F99, 0x4EC9B0),
            (HighlightKind.Number, 0x098658, 0xB5CEA8),
            (HighlightKind.Comment, 0x008000, 0x6A9955),
            (HighlightKind.Parameter, 0x001080, 0x9CDCFE),
            (HighlightKind.Function, 0x795E26, 0xDCDCAA),
        ];
        var result = new Dictionary<HighlightKind, EditorDecorationOptions>();
        foreach (var (kind, light, dark) in palette)
        {
            var name = $"squill-sql-{kind.ToString().ToLowerInvariant()}";
            CustomDecorationStyles.Register(name, new CustomDecorationStyle { Foreground = Rgb(light), DarkForeground = Rgb(dark) });
            result[kind] = new EditorDecorationOptions { InlineClassName = name };
        }

        return result;
    }

    private static ThemeColor Rgb(int rgb) => ThemeColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

    // Decorations cost O(total) per change, so only the lines around the viewport are decorated and the window follows the scroll.
    private async Task HighlightAsync(int generation)
    {
        var text = Text;
        var dialect = _dialect;
        var spans = await Task.Run(() => SqlHighlighter.Classify(text, dialect));
        if (generation != _generation)
        {
            return;
        }

        _spans = spans;
        _windowFirst = _windowLast = 0;
        ApplyWindow();
        HighlightApplied?.Invoke(this, EventArgs.Empty);
    }

    private (int First, int Last) VisibleLines()
    {
        var lineHeight = Math.Max(_editor.LineHeight, 1);
        var first = (int)(_editor.ScrollTop / lineHeight) + 1;
        var last = first + (int)(_editor.ActualHeight / lineHeight) + 1;
        return (Math.Clamp(first, 1, _editor.Model.LineCount), Math.Clamp(last, 1, _editor.Model.LineCount));
    }

    // LoomEditor has no icon API for its gutter (decoration classes are colors and borders only), so the icons of the lines in error
    // are drawn by SQuilL over the left of the line numbers and follow the scroll.
    private void PlaceErrorIcons()
    {
        _icons.Children.Clear();
        var lineHeight = Math.Max(_editor.LineHeight, 1);
        foreach (var (line, message) in _errors)
        {
            var top = ((line - 1) * lineHeight) - _editor.ScrollTop;
            if (top + lineHeight < 0 || top > _editor.ActualHeight)
            {
                continue;
            }

            var icon = new Grid { Width = ErrorIconSize, Height = ErrorIconSize };
            icon.Children.Add(new Ellipse { Fill = Squill.App.WinUI.Views.Tokens.Brush(_editor, "SquillDangerBrush") });
            icon.Children.Add(new TextBlock { Text = "!", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            ToolTipService.SetToolTip(icon, message);
            Canvas.SetLeft(icon, 3);
            Canvas.SetTop(icon, top + ((lineHeight - ErrorIconSize) / 2));
            _icons.Children.Add(icon);
        }
    }

    private void OnViewportChanged()
    {
        PlaceErrorIcons();
        var (first, last) = VisibleLines();
        if (_spans is not null && (first < _windowFirst + WindowPadding / 2 && _windowFirst > 1 || last > _windowLast - WindowPadding / 2 && _windowLast < _editor.Model.LineCount))
        {
            ApplyWindow();
        }
    }

    private void ApplyWindow()
    {
        if (_spans is not { } spans)
        {
            return;
        }

        var model = _editor.Model;
        var (visibleFirst, visibleLast) = VisibleLines();
        _windowFirst = Math.Max(1, visibleFirst - WindowPadding);
        _windowLast = Math.Min(model.LineCount, visibleLast + WindowPadding);
        var from = model.GetOffsetAt(new LoomPosition(_windowFirst, 1));
        var to = model.GetOffsetAt(new LoomPosition(_windowLast, model.GetLineMaxColumn(_windowLast)));
        var index = FirstSpanEndingAfter(spans, from);
        var decorations = new List<EditorDecoration>();
        for (; index < spans.Count && spans[index].Start < to; index++)
        {
            var s = spans[index];
            if (KindOptions.TryGetValue(s.Kind, out var options))
            {
                decorations.Add(new EditorDecoration(new LoomRange(model.GetPositionAt(s.Start), model.GetPositionAt(s.Start + s.Length)), options));
            }
        }

        _highlight.Set(decorations);
    }

    private static int FirstSpanEndingAfter(IReadOnlyList<HighlightSpan> spans, int offset)
    {
        int lo = 0, hi = spans.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (spans[mid].Start + spans[mid].Length <= offset)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
#endif
