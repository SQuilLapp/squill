# P22-11 - Avalonia: import connections from DBeaver, docs

Status: todo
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
- [ ] Headless test in `tests/Squill.App.Avalonia.Tests`: the dialog lists the rows of a view-model, `Import` disabled at 0 selected, `Enter` does not import.
- [ ] Implement.
- [ ] Drive (recipe 3), as P22-10; captures dark / French and light / English.
- [ ] Docs: README connections section (one line: import from DBeaver, passwords are never imported), `CHANGELOG.md` line under unreleased, remove the DBeaver entry from `docs/ideas.md`.
- [ ] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- Recipe 2 and 3 acceptance; docs updated.

## Risks
- None beyond P22-10.

## Suggested commit message
Import DBeaver connections from the Avalonia Database menu
