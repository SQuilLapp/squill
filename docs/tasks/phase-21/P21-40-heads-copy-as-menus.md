# P21-40 - WinUI and Avalonia: Copy as submenu in the grid and Script as items in the explorer

Status: done
Depends on: P21-39

## Goal
Reach the P21-39 formats from the grid's context menu and the explorer's table menu in both heads.

Exists today: grid copy key (`Ctrl+C`) in both `DataGridCanvas`es; explorer context menus with `Script as CREATE TABLE`.

## Design decisions (final)
- Grid context menu (both heads): `Copy` (TSV, unchanged), `Copy as >` with the formats, disabled items with a tooltip reason; `Ctrl+Shift+C` repeats the last chosen format.
- Explorer: `Script as >` submenu replacing the single `Script as CREATE TABLE` item (CREATE TABLE stays first).
- Code-built menus (no `ItemsSource`, WinUI). One card for both heads.

## Out of scope
- None.

## Tasks
- [x] Head tests; drive both exes (recipe 3), paste results into a query tab and run them on SQLite.
- [x] README line (editing data section), `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- The grid has no context menu today in one head: check first; if missing, add a minimal one with `Copy` and `Copy as`.

## Open points (defaults)
- None.

## Suggested commit message
Add Copy as and Script as menus to both heads

## Done notes
- Canvas (both heads): `BodyMenuRequested` (right click in the cells keeps a selection that holds the cell, otherwise selects it) and `CopyAgainRequested` (`Ctrl+Shift+C`). `QueryTabView` builds the menu in code (`Copy` = TSV, `Copy as >` with seven formats, Update/Delete disabled with a tooltip when `CanCopyAs` is false) and puts `CopyRequested` text on the clipboard; the cap notice is appended to the footer. The last format defaults to CSV.
- Explorer: `Script as >` (CREATE TABLE first, then SELECT, INSERT, UPDATE, DELETE) on table rows in both heads (views keep `Open definition` only).
- Driven (published exes via `dotnet publish -r win-x64`, Dark theme, SQLite, 5-row table): Avalonia and WinUI `Script as > SELECT / UPDATE` open a query tab and the SELECT runs; grid right click shows `Copy` and `Copy as`; Avalonia `Copy as > SQL UPDATE` (all rows, Ctrl+A) and WinUI `Copy as > CSV` and `> SQL UPDATE` pasted into the editor, the UPDATE scripts ran with 5 rows affected in both heads. AOT check (`eng/check-aot-warnings.ps1 -Head All`): baseline warnings only.
- NOT driven: Light theme, `Ctrl+Shift+C` repeat (headless Avalonia test covers the key), the disabled-item tooltip on a read-only result, WinUI items below the screen edge were clicked through UI Automation (the submenu of a result at the bottom of a 900 px window is clipped by the screen).
- Defect found and fixed while driving: Avalonia 12 raised the explorer menu `Opening` before the menu inherited the node, so every entry showed for every node and no click found its node. The tree now hands the node to the menu in a tunnelling `ContextRequested` handler.
