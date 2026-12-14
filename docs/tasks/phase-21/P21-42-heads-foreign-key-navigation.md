# P21-42 - WinUI and Avalonia: foreign key navigation from the grid

Status: done
Depends on: P21-41, P21-40

## Goal
Reach P21-41 from both grids: a context menu entry and a key, plus a small marker on FK header cells.

Exists today: the grid context menu of P21-40; header drawing with sort/filter marks (P17-07, P17-09).

## Design decisions (final)
- Context menu: `Go to referenced row` (`Ctrl+B` in the grid; with several FKs on the column, a submenu per FK) and `Referencing rows >` (one item per child table and FK).
- Header: a small key glyph on FK columns (both canvases, token colour).
- One card for both heads.

## Out of scope
- None.

## Tasks
- [x] Head tests; drive both exes (recipe 3) on the SQLite scenario (`commandes.client_id` -> `clients`).
- [x] README line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- `Ctrl+B` must not clash with an existing grid key: check both key maps.

## Open points (defaults)
- None.

## Suggested commit message
Navigate foreign keys from the grid in both heads

## Done notes
- Both canvases: `ForeignKeyColumns` (key glyph, muted token colour, drawn with the sort and filter marks), `ForeignKeyRequested` (`Ctrl+B`, no clash: the grid had no `B` binding, the editor only binds `Ctrl+Shift+B`) and `PressedRow` / `PressedColumn` (the cell under the right click, which may differ from the active cell when the selection holds it). `QueryTabView` of each head adds `Go to referenced row` (a submenu when several keys include the column) and `Referencing rows >` to the grid menu, code-built; `Ctrl+B` follows the single key or opens the submenu of the keys. Items are disabled when a key value is `NULL`. `ResultViewModel.HasSource` now raises a change so the header marks appear once the source table is mapped (it is mapped after the grid is shown).
- Driven (published exes, `dotnet publish -r win-x64`, SQLite `commandes.client_id` -> `clients`): Avalonia, Dark, English: glyph on `client_id`, menu, `Go to referenced row` (`clients` row 10482), `Referencing rows > commandes (client_id)` (2 rows), `Ctrl+B` opened the tab. WinUI, Light, French: glyph, menu, jump, referencing rows, `Ctrl+B`. AOT check (`eng/check-aot-warnings.ps1 -Head All`): baseline warnings only.
- Defects found and fixed while driving: WinUI `Ctrl+B` crashed (`EnsureVisible` ran on the previous result's layout after the tab switched; the key now returns right after the request); Avalonia read `_` as an access key (`client_id` shown as `clientid`; underscores doubled in the item text); `GitCommitDialog` (P21-38) used element-less `Tokens.Brush` without a theme repaint and failed `ThemeLookupScanTests` (now element brushes repainted on load and `ActualThemeChanged`).
- NOT driven: several keys on one column (submenu, composite keys: Presentation tests of P21-41 cover the lists), the NULL-disabled item, Avalonia Light and WinUI Dark, a `Ctrl+B` menu for several keys.
