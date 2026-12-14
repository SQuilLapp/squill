# P21-47 - Avalonia: the data compare view

Status: done
Depends on: P21-45, P21-46

## Goal
Same as P21-46 in the Avalonia head, then the README and changelog lines (and ADR 0015 "Not built" no longer lists data compare).

Exists today: `Views/SchemaCompareView.cs` (Avalonia).

## Design decisions (final)
- Same layout and behaviour as P21-46.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README "Home, compare, ..." section line, ADR 0015 note, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-46.

## Open points (defaults)
- None.

## Suggested commit message
Show the data compare view in the Avalonia head

## Done notes
- `Views/DataCompareView.cs` (Avalonia) mirrors the WinUI view; header actions sit on their own row, chips scroll sideways, detail and script rows keep a minimum height each. Wired in `MainWindow` and `WorkspaceTabList`. Tests: `DataCompareUiTests` (3 headless). AOT check for Avalonia: baseline only.
- Driven on the published AOT exe (dark, English, Windows): opened from the palette, pickers and swap, Compare, chip filter, row detail, Generate script, Run on the target (then 13 identical rows). Not driven: Save .sql dialog, the Columns flyout items, a narrow tab or short window, the light theme, French. Combo box pop-ups did not open under SendInput, so tables were chosen with the keyboard.
