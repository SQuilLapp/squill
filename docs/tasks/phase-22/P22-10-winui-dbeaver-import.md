# P22-10 - WinUI: import connections from DBeaver

Status: done
Depends on: P22-09, P22-21

## Goal
Show the DBeaver import in the WinUI head: a menu item, a palette action and the import dialog.

Exists today (checked in the code):
- `src/Squill.App.WinUI/MainWindow.Chrome.cs`: `BuildMenu()` builds the menus in code (`Menu("menu.file", Item(...)/Plain(...))`, Database menu around line 184); palette actions are registered with `Head("app.newConnection", "palette.action.app.newConnection", "menu.database", null, "action", ...)` around line 154.
- `src/Squill.App.WinUI/Services/WinUiDialogService.cs` implements `IDialogService` (`PickOpenFileAsync` around line 135).
- P22-09: `ConnectionListViewModel.ImportDBeaverCommand`, `IDialogService.ShowDBeaverImportAsync(DBeaverImportViewModel)`.

## Design decisions (final)
- Database menu item `Import from DBeaver...` right after `New connection`, and palette action `app.importDBeaver` (`palette.action.app.importDBeaver`), both calling `ImportDBeaverCommand`.
- `ShowDBeaverImportAsync` opens a `ContentDialog`: a list of rows (check box, name, engine, target, status, notes in a smaller line), `Import (n)` primary button disabled at 0, `Cancel`; after import the dialog shows `Result` and a `Close` button. `Enter` does not import (default button is `Cancel`).
- Rows are added to a `StackPanel` inside a `ScrollViewer` in code (no `ItemsSource`, recipe 3).

## Out of scope
- Avalonia (P22-11), the home page tile.

## Tasks
- [x] Text-check tests in `tests/Squill.App.WinUI.Tests` (menu item and palette action registered, the dialog file has no `ItemsSource`); catalog keys for the new labels.
- [x] Implement.
- [x] Drive (recipe 3) with the P22-08 fixtures (copy a `.dbp` built by the tests to a temp folder): menu, pick the file with the picker mode of `Drive-Window.ps1` (P22-21), untick, `Import`, the new profiles in the explorer; captures dark / English and light / French. A step that still cannot be driven is written `not driven (<why>)`.
- [x] Recipe 2 and 3 acceptance (WinUI, `Squill.Windows.slnx`).

## Acceptance criteria
- Recipe 2 and 3 acceptance.

## Risks
- The native file picker could not be driven in P20-10; P22-21 adds the picker mode this card relies on.

## Suggested commit message
Import DBeaver connections from the WinUI Database menu

## Notes (done)
- `Views/DBeaverImportDialog.cs` (ContentDialog, rows added in code, `Import (n)` primary kept open to show `Result`, then `Close`; `Cancel` is the default button). There is no `New connection` item in the Database menu, so `Import from DBeaver...` is its first item. Keys added: `menu.importDBeaver`, `palette.action.app.importDBeaver`, `connections.importDBeaver.importCount`, `.close` (en, fr).
- Driven on the published AOT exe with a hand-made `.dbp` (pg, mysql, sqlite, mongodb): menu, native picker (typed path + Enter), untick by mouse click on the check box, `Import (2)`, result line, `profiles.json` holds the new profiles; palette action `Import from DBeaver` found with Ctrl+K; second import shows `Already exists` rows unticked and the unmapped row disabled. Captures dark / English and light / French. The explorer list was not looked at (profiles checked in `profiles.json`). The `Invoke` mode does not toggle these check boxes: use `-Mode Mouse -X -Y`.
- AOT publish: only the existing third-party IL2104 / IL3053 warnings (Microsoft.Data.SqlClient, ConfigurationManager); none from SQuilL code.
- Caveat: the DBeaver reader (P22-08) was built from hand-written fixtures, not a real DBeaver export; the `.dbp` used here is hand-made too.
