#if SQUILL_LOOMEDITOR
using LoomEditor.Core.Model;
using LoomEditor.Core.Text;
using LoomEditor.Themes;
using LoomEditor.WinUI.Controls;
using Microsoft.UI.Xaml;
using LoomControl = global::LoomEditor.WinUI.Controls.LoomEditor;

namespace Squill.App.WinUI.Editors;

/// <summary>The JSON text of the cell preview pane: a LoomEditor control with the JSON grammar, line numbers and folding.</summary>
internal sealed class JsonTextView
{
    private readonly LoomControl _editor = new()
    {
        LanguageId = "json",
        DocumentUri = "squill://cell-preview",
        LineNumbersEnabled = true,
        FoldingEnabled = true,
        MinimapEnabled = false,
        StickyScrollEnabled = false,
    };

    // ResetText before the control is loaded is lost (measured on the published exe): the text waits for Loaded.
    private string? _pending;

    /// <summary>Initializes a new instance of the <see cref="JsonTextView"/> class with an empty document.</summary>
    public JsonTextView()
    {
        // ResetText raises a flush event, possibly after the call returned: only the user's edits are reported.
        _editor.Model.ContentChanged += (_, e) =>
        {
            if (!e.IsFlush)
            {
                TextChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        _editor.Loaded += (_, _) =>
        {
            ApplyTheme();
            if (_pending is { } waiting)
            {
                _pending = null;
                _editor.ResetText(waiting);
            }
        };
        _editor.ActualThemeChanged += (_, _) => ApplyTheme();
    }

    /// <summary>Raised after the text changed, by the user or by <see cref="SetText"/>.</summary>
    public event EventHandler? TextChanged;

    /// <summary>Gets the control to place in the pane.</summary>
    public FrameworkElement Control => _editor;

    /// <summary>Gets the text with LF line endings.</summary>
    public string Text => _pending ?? _editor.Model.GetValue(EndOfLinePreference.LF);

    /// <summary>Sets a value indicating whether the text is read-only; <c>Tab</c> then leaves the view instead of indenting.</summary>
    public bool IsReadOnly
    {
        set
        {
            _editor.IsReadOnly = value;
            _editor.TabMovesFocus = value;
        }
    }

    /// <summary>Sets a value indicating whether long lines wrap at the width of the view.</summary>
    public bool WordWrap
    {
        set => _editor.WordWrap = value ? EditorWordWrap.On : EditorWordWrap.Off;
    }

    /// <summary>Replaces the whole text and clears the undo history.</summary>
    /// <param name="text">The new text; line endings are converted to LF.</param>
    public void SetText(string text)
    {
        var lf = text.ReplaceLineEndings("\n");
        if (_editor.IsLoaded)
        {
            _pending = null;
            _editor.ResetText(lf);
        }
        else
        {
            _pending = lf;
        }
    }

    /// <summary>Gives the keyboard focus to the editor.</summary>
    public void Focus() => _editor.Focus(FocusState.Programmatic);

    private void ApplyTheme() => _editor.Theme = _editor.ActualTheme == ElementTheme.Light ? EditorTheme.Light : EditorTheme.Dark;
}
#endif
