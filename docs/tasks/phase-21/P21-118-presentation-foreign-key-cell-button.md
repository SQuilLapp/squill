# P21-118 - Presentation: which grid cells get a foreign key button, and what it opens

Status: done
Depends on: P21-41

## Goal
First card of the in-cell foreign key button requested by the owner on 2026-12-04 (P21-118 -> P21-119 -> P21-120). Today a foreign key is followed only from the grid's right-click menu (`Go to referenced row`) or the `grid.followForeignKey` key (`Ctrl+B`), and nobody finds it. The heads will draw a small arrow button at the right edge of every cell that can be followed. This card builds the shared, UI-free part: a per-column cache of the followable keys, a cheap per-cell test the canvas can call while drawing, the list of choices when a column belongs to several keys, the tooltip text, and the button geometry both canvases share for drawing and hit-testing. No head code changes here.

Exists today:
- `src/Squill.Presentation/Query/ResultViewModel.ForeignKeys.cs` (P21-41, sigil fixed by commit 7377844): `SetSource(SourceMapping?, SchemaSnapshot)` (raises `HasSource`), `ForeignKeysAt(int column)` (LINQ over the source table's keys, allocates a list on every call, includes keys whose referenced table is not in the snapshot), `CanFollow(KeyJump)` (builds the whole `FollowRequest`, formats every value with `CellFormatter.Format`: far too heavy per cell per frame), `OpenReferencedRowCommand`, `OpenReferencingRowsCommand`, `ReferencingTables(row)`, `OrdinalOf(sourceColumn)` (source column name -> result ordinal, never the header).
- Both heads call `ForeignKeysAt(c)` once per column in `ShowHeaderMarks()` to fill `DataGridCanvas.ForeignKeyColumns` (the key glyph of the header) and per action in `OnForeignKeyKey()` / `AddKeyItems()`.
- `src/Squill.Presentation/Results/GridLayout.cs`: shared pure grid geometry (`RowHeight`, `HeaderHeight`, `ColumnLeft`, `ColumnWidth`, `ColumnAt`, `VisibleRows`). Each head's canvas has `GutterWidth = 36` and `CellPadding = 8`.
- Keymap action `grid.followForeignKey` (`Ctrl+B`, `src/Squill.Presentation/Keymap/KeymapService.cs`); texts `results.fk.goTo`, `results.fk.referencing`.
- Tests: `tests/Squill.Presentation.Tests/Query/QueryTabForeignKeyTests.cs` (SQLite scenario, single and composite keys, every dialect for the generated SQL).

## Design decisions (final)
- **Cache, computed once in `SetSource`** (private field `Dictionary<int, ForeignKeyInfo[]> _followable`, cleared when the source is `null`): for each result column, the keys of `ForeignKeysAt(column)` that can be followed at all, that is the referenced table is found (`_schema.FindTable(key.ReferencedSchema, key.ReferencedTable) is not null`) and `key.Columns.Count == key.ReferencedColumns.Count`. Order = the order of `_source.Table.ForeignKeys`. Also cache, per key, the result ordinals of `key.Columns` (`int[]`), so the per-cell test does no name lookup. Nothing else changes `_followable`: the result columns do not change when a filter view replaces `DisplayGrid`.
- **New public members** on `ResultViewModel` (same partial file):
  - `IReadOnlySet<int> NavigableColumns` - the result columns that have at least one followable key (empty set when the source is unknown). Set in `SetSource`; `OnPropertyChanged(nameof(NavigableColumns))` raised next to `HasSource`.
  - `bool CanFollowAt(long row, int column)` - `true` when the column is in the cache, the row is in `DisplayGrid`, the row is not `RowState.Deleted` (`EditController?.GetRowState(row)`), and at least one of the column's followable keys has a non-`null` value in every one of its columns at that row (`DisplayGrid.GetCell(row, ordinal) is not null`). **No allocation, no string formatting, no LINQ**: it is called by the canvases for every visible cell of a navigable column on every frame.
  - `IReadOnlyList<ForeignKeyInfo> FollowChoicesAt(long row, int column)` - the followable keys of the column whose values are all non-`null` at that row, in cache order. Empty when `CanFollowAt` is false. Called on a click or a key press only, so it may allocate.
  - `string? FollowTipAt(long row, int column, string gesture)` - the tooltip of the button: `null` when there is no choice; one choice -> `results.fk.open` with `{0}` = `key.ReferencedTable` and `{1}` = the referenced columns joined by ", " ("Open clients · id"); several -> `results.fk.openChoose` with `{0}` = the count. When `gesture` is not empty, `" (" + gesture + ")"` is appended (the format of the WinUI toolbar's `FormatTip`). The heads pass `KeymapInput.Display("grid.followForeignKey")`.
  - `static string FollowChoiceText(ForeignKeyInfo key)` - the text of one item of the choice menu: `"{ReferencedTable} · {referenced columns} ({local columns})"`, for example `commandes · id, client_id (commande_id, client_id)`; identifiers only, no catalog text (same rule as the existing submenu items of `AddKeyItems`).
- `ForeignKeysAt`, `CanFollow`, the commands and the context menu behaviour are unchanged. The button and `Ctrl+B` will both execute `OpenReferencedRowCommand` with `new KeyJump((int)row, choice)` (P21-119 / P21-120).
- **Shared button geometry**, new file `src/Squill.Presentation/Results/GridFollowButton.cs` (`public static class`, pure, no UI type):
  - `public const double Width = 20` - the zone reserved at the right edge of a cell that has the button; `public const double GlyphSize = 12`; `public const double PillSize = 16`.
  - `public readonly record struct ButtonBox(double X, double Y, double Width, double Height)` with `bool Contains(double x, double y)` (half-open: left and top inclusive, right and bottom exclusive).
  - `public static ButtonBox? Box(GridLayout layout, long row, int column, double scrollX, double scrollY, double viewportWidth, double bodyHeight, double gutter)` - surface coordinates: `X = gutter + layout.ColumnLeft(column) + layout.ColumnWidth(column) - scrollX - Width`, `Y = layout.HeaderHeight + row * layout.RowHeight - scrollY`, `Width`, `RowHeight`; `null` when the zone is entirely outside the data viewport (`X + Width <= gutter`, `X >= gutter + viewportWidth`, `Y + RowHeight <= HeaderHeight`, `Y >= HeaderHeight + bodyHeight`) or the column index is out of range.
  - `public static (long Row, int Column)? CellAt(GridLayout layout, double x, double y, double scrollX, double scrollY, long rowCount, double gutter)` - the body cell under a surface point, `null` in the header, the gutter, past the last row or past the last column (no clamping, unlike `SelectAt`).
  - `public static double TextRoom(double columnWidth, double cellPadding, bool hasButton)` - `columnWidth - 2 * cellPadding - (hasButton ? Width : 0)`, the width the cell text may use; the canvases trim to it and right-align numbers against it, so the text never runs under the button.
  - The heads draw and hit-test with the **same** `Box` call, so what is drawn is what is clicked at every scroll offset and DPI (both canvases work in logical units).
- **Texts** (both catalogs `UiTextCatalogEn.cs` / `UiTextCatalogFr.cs`, next to `results.fk.*`):
  - `results.fk.open`: "Open {0} · {1}" / "Ouvrir {0} · {1}".
  - `results.fk.openChoose`: "Choose the row to open: {0} keys" / "Choisir la ligne à ouvrir : {0} clés" (always 2 or more, no plural form needed; French space before the colon as in P21-115).

## Out of scope
- Any head change (P21-119 WinUI, P21-120 Avalonia).
- The referencing direction (rows of other tables that point to this row): it stays in the right-click menu only. It is a row-level action with one entry per child table and key, not tied to a cell value, so a cell button does not fit it; a gutter button would be a separate card.
- A UI Automation peer for the grid, `Ctrl+click` navigation, following a key from a result without a single source table (joins, renamed columns), changing `ForeignKeysAt` / `CanFollow` semantics.

## Tasks
- [x] Tests first, `tests/Squill.Presentation.Tests/Query/ForeignKeyCellButtonTests.cs`, on the SQLite scenario of `QueryTabForeignKeyTests` (reuse its `RunOn` helper; add test-local tables where the scenario lacks a case):
  - `NavigableColumns`: single key column present; non-key columns absent; empty with an unknown source (a join); a key whose referenced table is not in the snapshot is absent; a renamed column (`SELECT client_id AS c ...`) is absent.
  - `CanFollowAt`: true on a non-null key cell; false on a `NULL` cell; false for a composite key when another key column is `NULL`; false out of range (row -1, row = `RowCount`, column -1); false on a row marked deleted in the editor; still correct through an active filter view (row index of `DisplayGrid`).
  - `CanFollowAt` allocates nothing: `GC.GetAllocatedBytesForCurrentThread()` delta is 0 over 1 000 calls on a loaded result (warm up once first).
  - `FollowChoicesAt`: one key -> one choice; a column in two keys (a single key and a composite key sharing a column) -> two choices in schema order; a choice whose other column is `NULL` is dropped; executing `OpenReferencedRowCommand` with the first choice raises the same `FollowRequest` as the menu path.
  - `FollowTipAt` in English and French (`UiText.Override`): one key with and without a gesture, several keys, `null` without a choice. `FollowChoiceText` for a single and a composite key.
- [x] Tests `tests/Squill.Presentation.Tests/Results/GridFollowButtonTests.cs`: `Box` at scroll 0 and scrolled (x and y), `null` for a zone scrolled out on each side, `Contains` edges (half-open), `CellAt` in the header / gutter / past the last row and column / a normal cell at a scroll offset, `TextRoom` with and without the button.
- [x] Implement the cache, the four members, `GridFollowButton`, both catalog entries; catalog parity, used-keys and string scanner green.
- [x] XML doc on every new public type and member (grep check).

## Acceptance criteria
- Recipe 2 acceptance ([recipe.md](recipe.md)).
- `CanFollowAt` is allocation-free (test above) and the existing `QueryTabForeignKeyTests` stay green unchanged.

## Risks
- A per-cell test that is slow or allocates makes scrolling stutter in both heads: everything per key is precomputed in `SetSource`; the test reads cells only.
- `DisplayGrid` switches between the editor's grid and the filter view: always read through `DisplayGrid` at call time, never cache the source object.
- A key column renamed in the result (`SELECT a AS b`) must not match: go through `OrdinalOf` (source column name), as P21-41 does.

## Open points (defaults)
- A row inserted in the grid and not yet saved shows the button when its key value is filled, and following it reads the typed value (same as the menu today). Default: allowed; only deleted rows are excluded.
- If P21-115 is done first, `FollowTipAt` may call `ResultHeaderText.WithShortcut` instead of appending the gesture itself; same output, so either is fine.

## Outcome
- Claims checked against the code before coding: `ForeignKeysAt`, `CanFollow`, `OrdinalOf`, `GridEditController.GetRowState`, `GridLayout` and the sigil of commit 7377844 (`@pN`) all match the card; no deviation.
- One test adjusted: SQLite refuses to insert rows into a table whose key points to a missing table, so the `orphan` table is empty and the missing-referenced-table case is asserted on `NavigableColumns` only. The two-key test compares with `ForeignKeysAt` order, because the SQLite reader lists keys in its own order (`PRAGMA foreign_key_list`), not in declaration order.
- `FollowChoicesAt` re-checks the values per key (it may allocate); `CanFollowAt` allocates nothing (test over 1 000 calls).

## Suggested commit message
Decide which grid cells can follow a foreign key and share the button geometry
