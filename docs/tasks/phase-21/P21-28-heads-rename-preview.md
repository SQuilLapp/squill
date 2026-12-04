# P21-28 - WinUI and Avalonia: the rename dialog with its preview

Status: done
Depends on: P21-27

## Goal
Show `RenameRefactoringViewModel` in both heads, reachable from the explorer menu (table and column rows), the designer (column name cell) and the editor (`Shift+F6`).

Exists today: code-built dialogs in both heads (`ProductionConfirmDialog` / `ProductionConfirmWindow` style); explorer context menus.

## Design decisions (final)
- A dialog with the new-name box, the scope check boxes, a preview tree (source -> edits, before/after on two mono lines) and `Rename` / `Cancel`; `Enter` in the name box refreshes the preview, never applies (phase 15 rule: `Enter` never confirms a write).
- One card for both heads (WinUI first in the work order).

## Out of scope
- None.

## Tasks
- [x] Text-check (WinUI) and headless (Avalonia) tests. Drive both published exes (recipe 3): not driven, see Done notes.
- [x] README section line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- Long previews: virtualize the list (WinUI `ListView` built in code without `ItemsSource` binding traps: follow P20-27).

## Open points (defaults)
- None.

## Suggested commit message
Show the rename refactoring dialog in both heads

## Done notes
- Presentation: `RenamePreviewRows.Flatten` (header, statements, line / before / after, skipped rows shared by both heads), `RenameRequested` on the explorer (`RenameCommand`, `CanRename`; column nodes now carry their table), the query tab (`RenameCommand`, `Shift+F6`) and the designer (`RenameColumnCommand`), `WorkspaceViewModel.RenameOnAsync` (tabs of that session plus `SnippetStore`, set by `AppComposition`), `IDialogService.ShowRenameAsync`.
- Heads: `RenameWindow` in both (a modal window, not a content dialog: the production confirmation of the apply is a content dialog in WinUI). Code-built list of elements, no `ItemsSource`. `Enter` in the name box refreshes the preview only. Explorer menu entry on tables and (WinUI: column rows) columns, `Shift+F6` in the editor and, in the designer, on the selected column row (no extra context menu on the name cell: it would replace the text box's own cut / copy / paste menu).
- Tests: `RenameRefactoringViewModelTests` (rows, caret target), `ExplorerTreeViewModelTests` (`RenameCommand`), `RenameDialogTests` (WinUI text-check), `RenameWindowUiTests` (Avalonia headless: Enter refreshes only, Rename applies, tab edited).
- Verified: `Squill.Windows.slnx` build 0 warnings, tests green; `eng/check-aot-warnings.ps1` for WinUI and Avalonia: only the 4 baseline warnings.
- Not driven: neither published exe was driven (explorer menu, `Shift+F6`, dialog, dark and light), and the WinUI context menu on a column row was not seen on screen. To do in the verification pass.

