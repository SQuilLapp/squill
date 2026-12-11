# P22-11 - Avalonia: import connections from DBeaver, docs

Status: done
Depends on: P22-09, P22-10

## Goal
Same as P22-10 in the Avalonia head; then the README line, the changelog line, and `docs/ideas.md` updated (the idea is built).

Exists today (checked in the code):
- `src/Squill.App.Avalonia/MainWindow.axaml`: menus in XAML (File around line 108, Database around line 135); palette `Head(...)` registrations in `MainWindow.axaml.cs` around line 221.
- `src/Squill.App.Avalonia/Services/AvaloniaDialogService.cs` (`PickOpenFileAsync` around line 119).
- P22-09 view-models, P22-10 WinUI dialog as the reference.

## Design decisions (final)
- Same menu item, palette action and dialog as P22-10 (a `Window` with the rows, `Import (n)`, `Cancel`, then `Result` and `Close`; `Enter` never imports).

## Out of scope
- WinUI.

## Tasks
- [x] Headless test in `tests/Squill.App.Avalonia.Tests`: the dialog lists the rows of a view-model, `Import` disabled at 0 selected, `Enter` does not import.
- [x] Implement.
- [x] Drive (recipe 3), as P22-10; captures dark / French and light / English.
- [x] Docs: README connections section (one line: import from DBeaver, passwords are never imported), `CHANGELOG.md` line under unreleased, remove the DBeaver entry from `docs/ideas.md`.
- [x] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- Recipe 2 and 3 acceptance; docs updated.

## Risks
- None beyond P22-10.

## Suggested commit message
Import DBeaver connections from the Avalonia Database menu

## Notes (done)
- `Views/DBeaverImportWindow.cs` (a `Window`, rows added in code, `Import (n)` disabled at 0, `Cancel` is the default button, after the import `Result` and `Close`), `ShowDBeaverImportAsync` in `AvaloniaDialogService`, Database menu item first in the menu (as in WinUI), palette action `app.importDBeaver`. Test: `DBeaverImportWindowUiTests` (rows listed, `Import` disabled at 0, Enter imports nothing).
- Driven on the published AOT exe with a hand-made `.dbp` (pg, mysql, sqlite, mongodb): menu, native picker (typed path + Enter), untick by mouse click (`-Mode Mouse -X -Y` takes logical window coordinates here), `Import (2)`, result line, `profiles.json` holds the new profiles; a second import in light / English shows `Already exists` rows unticked and the mongodb row not importable; the palette action opens the picker. Captures dark / French and light / English. The explorer list was not looked at. The status column was widened after the drive (text was cut) and not re-driven.
- AOT publish: only the existing third-party IL2104 / IL3053 warnings (Microsoft.Data.SqlClient, ConfigurationManager).
- Docs: README line, CHANGELOG line, DBeaver entry removed from `docs/ideas.md`.
- Caveat: the DBeaver reader (P22-08) was built from hand-written fixtures, not a real DBeaver export; the `.dbp` used here is hand-made too.
