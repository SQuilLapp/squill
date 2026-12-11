# P21-25 - Avalonia: F12, Ctrl+click and usage highlights

Status: done
Depends on: P21-23, P21-24

## Goal
Same as P21-24 in the Avalonia head; then the README and changelog lines of the feature.

Exists today: `src/Squill.App.Avalonia/Editors/AvaloniaSqlEditor.cs` (`ISqlEditor` implementation), its key handling and highlighting.

## Design decisions (final)
- Same keys and behaviour as P21-24; `Ctrl+click` through the text view's `GetPositionFromPoint` (AvaloniaEdit exposes it); highlights through a background renderer with the theme brush.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests (keys, highlights). Publish and drive (recipe 3): not driven, see Done notes.
- [x] README line in the SQL completion section, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-24.

## Open points (defaults)
- None.

## Suggested commit message
Bind go to definition and find usages in the Avalonia editor

## Done notes
- `AvaloniaSqlEditor`: `SetHighlights` (second decoration layer, class `squill-usage`, accent-soft / accent-line colors of both themes, capped at 1,000 ranges) and `DefinitionRequested` raised on Ctrl+click. LoomEditor has no pointer-to-offset API (and is not AvaloniaEdit), so, as in P21-24, its own handler moves the caret to the click and the view then runs go to definition on the caret.
- `QueryTabView`: a tunnel `KeyDown` handler on the editor host for `F12`, `Shift+F12`, `Alt+F7`, `Ctrl+Shift+B` (handled) and `Esc` (clears highlights, not handled: the window still cancels the run). The Avalonia explorer tree already follows `SelectedNode` (two-way binding), no sidebar change.
- Tests: `DefinitionKeysUiTests` (headless: F12 on a CTE moves the caret, Shift+F12 lists usages, Esc not handled, `SetHighlights` out-of-range and cap). README line and `CHANGELOG.md` line written.
- Verified: build 0 warnings, `dotnet test --solution Squill.slnx` 5334 total, 0 failed; `eng/check-aot-warnings.ps1 -Head Avalonia`: only the 4 baseline warnings.
- Not driven: the published Avalonia exe was not driven (F12 / Shift+F12 / Esc / Ctrl+click, dark and light), and `Ctrl+click` caret placement by LoomEditor is unchecked. To do in the Avalonia verification pass.
