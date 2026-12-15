# P24-10 - WinUI: the JSON text of the preview pane in LoomEditor

Status: todo
Depends on: P24-09 (independent of P24-01 ... P24-08)

## Goal
In the WinUI cell preview pane, the `Text` view of a JSON value (when `CellPreviewViewModel.UseHighlightedText`) is a LoomEditor control from the published `LoomEditor.WinUI` package with JSON colouring, line numbers, folding of objects and arrays, find (`Ctrl+F`) and the `Wrap lines` switch, read-only or editable as the cell allows. Everything else in the pane (tree, map, binary viewer, the plain box for non-JSON or very long values) is unchanged.

Exists today (checked in the code at `7917d55`):
- `src/Squill.App.WinUI/Views/CellPreviewPanel.cs`: one pane per query tab (`QueryTabView._preview`). A plain `TextBox _text` in row 3 of the grid shares the cell with `_tree`, `_binary`, `_map`; `Sync()` sets `_text.Text` when the normalized texts differ, `_text.IsReadOnly = !m.CanEdit || m.IsTruncated`, and the visibility of each view; `_text.TextChanged` writes back `_model.Text` unless `_syncing`; `CopyingToClipboard` copies `FullValue` when the whole truncated head is selected; `Paste` is replaced by `PasteAsync` (busy popup for long pastes); `Paint()` on construction, `Loaded` and `ActualThemeChanged` (P20-42).
- `src/Squill.App.WinUI/Editors/LoomSqlEditor.cs` (`#if SQUILL_LOOMEDITOR`, always defined by the csproj): how the head creates the control (`using LoomControl = global::LoomEditor.WinUI.Controls.LoomEditor;`), sets `_editor.Theme = ActualTheme == ElementTheme.Light ? EditorTheme.Light : EditorTheme.Dark` on `Loaded` and `ActualThemeChanged`, reads text with `Model.GetValue(EndOfLinePreference.LF)`, writes with `ResetText(...)`, listens to `Model.ContentChanged`.
- Package: `LoomEditor.WinUI` **0.7.0** (`Directory.Packages.props`), which brings `LoomEditor.TextMate` 0.7.0 with **embedded TextMate grammars, `json` among them** (also `xml`, `sql`, `yaml`...; `BuiltInLanguages.Ids`) and `onig.dll` for win-x64 / win-arm64. Checked in the package XML docs and embedded resource names, not run: `LanguageId` ("one of BuiltInLanguages.Ids ... an unknown language is plain text"), `IsReadOnly` (selection, copy, find, scrolling still work), `WordWrap` (`EditorWordWrap.Off` / `On`), `LineNumbersEnabled`, `FoldingEnabled` (indentation folding, `IndentRangeProvider`), `MinimapEnabled`, `StickyScrollEnabled`, `TabMovesFocus`, `Theme` (plain property), `ResetText`, a `FindWidget` (`actions.find`). No `Dispose` method in 0.7.0.
- Tests: `tests/Squill.App.WinUI.Tests/CellPreviewPanelTests.cs` (text scans of the linked source `Xaml\CellPreviewPanel.cs`).

## Design decisions (final)
- **The control comes only from the NuGet package** `LoomEditor.WinUI` already referenced. Never a project reference to `D:\LoomEditor`, never an edit of `D:\LoomEditor` or `D:\LoomTerminal` (read them only to learn the API). If 0.7.0 cannot do a step below (no JSON colours in the published exe, `LanguageId = "json"` ignored, folding absent, a crash), **stop and report** (Done notes, a proposed card fix and what LoomEditor would need); do not write a JSON highlighter with decorations, a WebView or any other workaround.
- New `internal sealed class JsonTextView` in `src/Squill.App.WinUI/Editors/JsonTextView.cs`, inside `#if SQUILL_LOOMEDITOR` like `LoomSqlEditor`, one-line `<summary>`. It owns one `LoomControl` with `LanguageId = "json"`, `DocumentUri = "squill://cell-preview"`, `LineNumbersEnabled = true`, `FoldingEnabled = true`, `MinimapEnabled = false`, `StickyScrollEnabled = false`; members: `FrameworkElement Control`, `string Text { get; }` (LF), `void SetText(string)` (`ResetText`, LF line endings), `bool IsReadOnly { set; }` (also sets `TabMovesFocus = value`, so `Tab` leaves a read-only view and indents an editable one; `Ctrl+M` still toggles), `bool WordWrap { set; }`, `event EventHandler? TextChanged` (from `Model.ContentChanged`), `void Focus()`. Theme exactly as `LoomSqlEditor.ApplyTheme` (on `Loaded` and `ActualThemeChanged`). No other abstraction: the pane hosts it directly, the view-model knows nothing of it.
- **Pane** (`CellPreviewPanel`):
  - The view is created **lazily**, the first time `Sync` needs it (`_json ??= new JsonTextView()`), added to row 3 of the grid, and kept for the life of the pane (one editor per query tab at most, beside the SQL editor).
  - `var highlighted = m.UseHighlightedText && !treeShown && !binary && !map;`. When highlighted: `_json` visible, `_text` collapsed **and emptied** (`_text.Text = ""` so the native box never holds the big value); `_json.SetText(m.Text)` only when `NormalizeLineBreaks(_json.Text) != NormalizeLineBreaks(m.Text)` (as for the box today, so a keystroke echoed back by the model does not reset the caret and undo); `_json.IsReadOnly = !m.CanEdit` (`IsTruncated` is always false here). When not highlighted: today's box path unchanged, and `_json` (if created) collapsed and cleared with `SetText("")` once, so a large model is not kept in memory.
  - `_json.TextChanged` writes `_model.Text` unless `_syncing`, exactly as the box does. Apply, Format, the error line and `IsDirty` therefore work unchanged: `Format` rewrites `m.Text`, `Sync` resets the editor text (the undo stack is cleared then, as `ResetText` documents; acceptable, same as selecting another cell).
  - Copy: the editor's own `Ctrl+C` / `Ctrl+A` copy the pretty text, like the box for a value that is not truncated; the `CopyingToClipboard` whole-value hook stays on the box only (a highlighted value is never truncated). Paste: the editor's own paste; `PasteAsync` and `BusyChanged` stay on the box only.
  - Pane closed (`IsOpen` false) or `Attach(null)`: `_json?.SetText("")`. No `Dispose` exists in 0.7.0; the control releases its Win2D canvas when unloaded (package behaviour, not verified: check the private bytes in the drive).
  - **Wrap**: a `ToggleButton _wrap` (`m.WrapLabel`, same 26 px style as `_viewText`) in the footer, left of `Format`; visible when `m.ShowWrap && !treeShown && !map`; `IsChecked = m.WrapLines`; `Click` sets `m.WrapLines`. `Sync` applies it to `_json.WordWrap` and to `_text.TextWrapping` (`Wrap` / `NoWrap`).
  - Theme: the editor follows its own `ActualTheme` (dark / light base themes of LoomEditor, like the SQL editor; SQuilL custom theme presets do not recolour it, as for the SQL editor). No `Application.Current.Resources[...]` brush lookup, no `ItemsSource` anywhere (AOT trap).
- If `Ctrl+F` in the focused editor is taken by a window-level accelerator instead of LoomEditor's find, record it in the Done notes with the accelerator's owner and do not rebind keys in this card.

## Out of scope
- Avalonia (P24-11). XML / SQL / plain-text LoomEditor views, raising the plain-text caps, a context menu on the editor, persisting `Wrap lines`. README and changelog (P24-11 writes them).

## Tasks
- [ ] Tests first (see them fail): in `tests/Squill.App.WinUI.Tests/CellPreviewPanelTests.cs`, link `src/Squill.App.WinUI/Editors/JsonTextView.cs` as `Content` (`Link="Xaml\JsonTextView.cs"`, like the existing links) and add:
  - `Pane_shows_json_text_in_loomeditor`: the pane source contains `UseHighlightedText`, `JsonTextView`, `WrapLines`, `WrapLabel`, `_text.Text = ""` and does not contain `ItemsSource`.
  - `Json_text_view_uses_the_json_grammar_and_follows_the_theme`: `JsonTextView.cs` contains `LanguageId = "json"`, `FoldingEnabled = true`, `LineNumbersEnabled = true`, `MinimapEnabled = false`, `ActualThemeChanged`, `EditorTheme.Light`, `ResetText(`, `TabMovesFocus`, `#if SQUILL_LOOMEDITOR`, and no `Application.Current.Resources[`.
- [ ] Implement `JsonTextView` and the pane changes above. XML doc / one-line summary check by grep.
- [ ] `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.Windows.slnx -c Release` green.
- [ ] `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI`: baseline warnings only. Check that `onig.dll` is in the published folder next to `Squill.App.WinUI.exe`.
- [ ] Drive (recipe 3 of [phase 21](../phase-21/recipe.md)) on the **published** exe with `tools/visual/Drive-Window.ps1`, scratch `SQUILL_DATA_DIR`, a throwaway SQLite database from `tools/visual/New-VisualProfile.ps1 -Scenario Full` (as P20-42). In a query tab run `create table docs(id integer primary key, body text); insert into docs(body) values ('{"name":"Ada","tags":["a","b"],"nested":{"n":1,"ok":true,"none":null}}'), ('{"a":');` then open `docs` data (editable) and select the first `body` cell. Captures, light / English and dark / French:
  1. pane on `Tree`, then `Text`: keys, strings, numbers, `true` / `null` in distinct colours, line numbers, folding chevrons; readable on the pane background.
  2. click the chevron of `nested`: the object folds; `Ctrl+F`, type `ok`: the find widget opens and the match is highlighted.
  3. `Wrap lines` on with the pane narrowed: long lines wrap; off again.
  4. change `"Ada"` to `"Grace"`: `Apply` enabled; `Apply`, the grid cell shows the new value (pending edit); remove a `}`: the error line shows and `Apply` is disabled; `Format` on the fixed text re-indents.
  5. the second row (`{"a":`, invalid): the plain box, no colours.
  6. a JSON over `MaxHighlightedChars` (`with recursive n(i) as (select 1 union all select i+1 from n where i < 120000) select json_group_array(json_object('i', i, 's', 'xxxxxxxx')) from n`): head, notice, plain read-only box, as before; a JSON of about 200 KB (same query, `i < 5000`): whole, highlighted; time from the click to the painted text, read from the capture timestamps or a stopwatch around `Drive-Window.ps1`. If 1 MB of pretty JSON takes clearly more than 500 ms to show, lower `MaxHighlightedChars` (P24-09 constant) and write the measurement in the Done notes.
  7. theme switched in the settings while the pane shows the editor, light -> dark -> light: the editor recolours without reopening.
  8. select 20 different cells and close the pane; private bytes of the process before and after (`Get-Process`), written in the Done notes (no threshold, a hint for leaks).
  Read every PNG; captures are not committed. A step that cannot be driven is written `not driven (<why>)`.
- [ ] Close the app, `dotnet build-server shutdown`, remove the scratch folder. Set the P24-10 row of `docs/tasks/README.md` to `done`, Done notes (what 0.7.0 did and did not do, `MaxHighlightedChars` kept or changed, `Ctrl+F` owner).

## Acceptance criteria
- Build 0 warnings (`Squill.Windows.slnx`), tests green, AOT check baseline only, captures read in both themes (or `not driven (<why>)`).
- A JSON value under the cap shows in the editor with colours, line numbers, folding and find; editing and `Apply` work when the cell is editable; read-only otherwise; non-JSON and over-cap values behave exactly as before.

## Risks
- Two LoomEditor instances per query tab (SQL editor and this one): created lazily, cleared when unused; watch the private bytes of step 8.
- `ResetText` on every external change of `m.Text`: guarded by the normalized comparison; a missing guard would reset the caret on each keystroke (step 4 shows it).
- High contrast: LoomEditor draws with the system scheme while it is on (package behaviour); not driven.

## Suggested commit message
Show the JSON text of the WinUI preview pane in LoomEditor with colours, folding and find
