# P24-11 - Avalonia: the JSON text of the preview pane in LoomEditor; README and changelog

Status: todo
Depends on: P24-10 (independent of P24-01 ... P24-08)

## Goal
The Avalonia twin of P24-10: the `Text` view of a JSON value in the Avalonia cell preview pane is a LoomEditor control from the published `LoomEditor.Avalonia` package, with the same behaviour (JSON colours, line numbers, folding, find, `Wrap lines`, read-only or editable, same cap). Last card of the feature: it writes the README sentence and the changelog line.

Exists today (checked in the code at `7917d55`):
- `src/Squill.App.Avalonia/Views/CellPreviewPanel.cs`: same structure as WinUI (a `TextBox _text` in a `Grid center` with `_tree`, `_binary`, `_map`; `Sync()`; `TextChanged` write-back; `CopyingToClipboard` and `PastingFromClipboard` hooks); brushes bound with `GetResourceObservable`, so they follow the theme.
- `src/Squill.App.Avalonia/Editors/AvaloniaSqlEditor.cs`: the head already uses **LoomEditor** (not AvaloniaEdit) for the SQL editor: `using LoomControl = global::LoomEditor.Avalonia.Controls.LoomEditor;`, font bound to `SquillFontMono`, `Theme` set on `ActualThemeVariantChanged` (`ThemeVariant.Light` -> `EditorTheme.Light`), `WordWrap` through `EditorWordWrap`, `UseCompactLayout()` (used by `TableDesignerView`). `App.axaml` already adds `<loom:LoomEditorStyles />`.
- Package: `LoomEditor.Avalonia` **0.7.0** (Avalonia 12; Windows, macOS, Linux; "Native AOT compatible, no web view" per its README), with `LoomEditor.TextMate` 0.7.0 (embedded `json` grammar; Oniguruma native libraries for win, linux and osx, x64 and arm64). Same public surface as WinUI for this card (checked in its XML docs, not run): `LanguageId`, `IsReadOnly`, `WordWrap`, `LineNumbersEnabled`, `FoldingEnabled`, `MinimapEnabled`, `StickyScrollEnabled`, `TabMovesFocus`, `Theme`, `ResetText`, `Controls.Find.FindWidget`. No `Dispose`.
- Tests: `tests/Squill.App.Avalonia.Tests/CellPreviewPanelUiTests.cs` (headless; `PreviewPane_JsonValue_ShowsTheTreeAndTheToggleSwitchesToText`, `PreviewPane_TruncatedValue_ShowsHeadNoticeAndIsReadOnly`, ...).
- `README.md` line 119 (the JSON tree sentence); `CHANGELOG.md` `## [Unreleased]` (`_Nothing yet._` at `7917d55`; P24-02 or P24-08 may have replaced it).

## Design decisions (final)
- Same rules as P24-10, adapted: **only the NuGet package** `LoomEditor.Avalonia`; never `D:\LoomEditor` references or edits. If 0.7.0 cannot do a step (no JSON colours in the published exe or headless, `"json"` ignored, no folding, a crash), **stop and report** with a proposed card fix; no hand-made highlighter, no WebView, no fallback to AvaloniaEdit.
- New `internal sealed class JsonTextView` in `src/Squill.App.Avalonia/Editors/JsonTextView.cs` with the members of the WinUI one (`Control Control`, `Text`, `SetText`, `IsReadOnly` + `TabMovesFocus`, `WordWrap`, `TextChanged`, `Focus`), `LanguageId = "json"`, `DocumentUri = "squill://cell-preview"`, line numbers and folding on, minimap and sticky scroll off, font bound to `SquillFontMono`, theme as `AvaloniaSqlEditor.ApplyTheme` (`ActualThemeVariantChanged` and once at construction). Not shared with WinUI through `Squill.App.Shared`: the control types and theme APIs differ, and the SQL editors are per head too.
- Pane: exactly the P24-10 rules (lazy single instance in `center`; `highlighted = m.UseHighlightedText && !treeShown && !binary && !map`; box emptied while highlighted; normalized-text guard before `SetText`; write-back unless `_syncing`; `IsReadOnly = !m.CanEdit`; `SetText("")` when leaving the highlighted path, when the pane closes and on `Attach(null)`; copy / paste hooks stay on the box; `_wrap` `ToggleButton` with the `ghost` class in the footer, applied to `_json.WordWrap` and `_text.TextWrapping`). Avalonia popups (the find widget) are invisible to the capture tools (P20-19): check them through the control state when a capture cannot show them.

## Out of scope
- WinUI (P24-10). XML / SQL / plain-text editors, a context menu, persisting `Wrap lines`, Linux and macOS drives (the package carries their native libraries; not run).

## Tasks
- [ ] Tests first in `CellPreviewPanelUiTests` (headless; find the control with `GetVisualDescendants().OfType<global::LoomEditor.Avalonia.Controls.LoomEditor>()`); see them fail:
  - `PreviewPane_JsonText_ShowsTheLoomEditorWithTheJsonLanguage`: JSON cell, switch to `Text`: one LoomEditor visible, `LanguageId == "json"`, its model text equals `model.Text` (LF), the `TextBox` hidden and empty, `IsReadOnly == !model.CanEdit`.
  - `PreviewPane_JsonTextEdit_UpdatesTheModelAndApplyRuns`: editable JSON cell; replace the editor text (`ResetText` or a model edit); `model.Text` follows, `IsDirty`, `ApplyCommand.CanExecute`.
  - `PreviewPane_TruncatedOrPlainValue_KeepsTheTextBox`: a long plain text and a JSON over `MaxHighlightedChars`: the box visible, the editor absent or hidden with empty text.
  - `PreviewPane_WrapSwitch_SetsWordWrapAndTextWrapping`.
  If the headless platform cannot create the LoomEditor control (native Oniguruma or rendering), write the reason in the Done notes, keep the facts that do not need it, and rely on the drive; do not mock the control.
- [ ] Implement `JsonTextView` and the pane changes. XML doc / one-line summary check by grep.
- [ ] `README.md`, append to the JSON tree bullet (line 119) this sentence (with the final `MaxHighlightedChars` of P24-10):

  ```
  The `Text` side shows the JSON in the code editor: colours, line numbers, folding of objects and arrays, `Ctrl+F` and a `Wrap lines` switch; it can be edited and applied when the cell can be. A JSON text over 1,000,000 characters stays in the plain text view.
  ```
- [ ] `CHANGELOG.md`, under `## [Unreleased]`: if `_Nothing yet._` is still there, replace it with `### Added` and the line below; otherwise add the line to the existing `### Added` list, or add an `### Added` list before `### Changed`: `- Cell preview: the Text view of a JSON value uses the code editor, with JSON colours, line numbers, folding, find and a Wrap lines switch (both heads).`
- [ ] `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green.
- [ ] `rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia`: baseline warnings only; the Oniguruma native library (`onig.dll`) is in the published folder.
- [ ] Drive (recipe 3 of [phase 21](../phase-21/recipe.md)): `artifacts/aot-check/avalonia/Squill.App.Avalonia.exe`, scratch `SQUILL_DATA_DIR`, the same throwaway SQLite database and `docs` table as P24-10, `tools/visual/Drive-Window.ps1`; captures light / English and dark / French of steps 1 to 5 and 7 of P24-10 (folding, find through state if the popup is not captured, wrap, edit and Apply, invalid JSON on the box, theme switch at run time). If the driver cannot select a cell on the canvas grid (P20-40), write `not driven (<why>)` and rely on the headless facts. Read every PNG and compare with the WinUI captures of P24-10; captures are not committed.
- [ ] Close the app, `dotnet build-server shutdown`, remove the scratch folder. Set the P24-11 row of `docs/tasks/README.md` to `done`, Done notes.

## Acceptance criteria
- Build 0 warnings, tests green, AOT check baseline only, captures read (or `not driven (<why>)`), README sentence and changelog line present.
- Same behaviour as WinUI P24-10 for JSON under the cap, over the cap, invalid JSON, read-only and editable cells.

## Risks
- Headless tests and native Oniguruma: tokenization may not run headless; the facts check language id, text and visibility, not colours (colours are checked in the drive).
- The changelog may already hold P24-02's `### Changed` and P24-08's lines: add, never replace them.

## Suggested commit message
Show the JSON text of the Avalonia preview pane in LoomEditor; note it in the README and changelog
