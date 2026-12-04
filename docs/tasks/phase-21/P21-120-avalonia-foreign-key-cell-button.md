# P21-120 - Avalonia: a foreign key button inside the grid cell

Status: done
Depends on: P21-118, P21-119

## Goal
Same in-cell foreign key button as P21-119 in the Avalonia head, then the README and changelog lines. Last card of the feature (P21-118 -> P21-119 -> P21-120).

Exists today:
- `src/Squill.App.Avalonia/Controls/DataGridCanvas.cs` (a `Control` with `Render(DrawingContext)`, logical units): `DrawCell` (fills, text through `Text(value, brush, face, struck, room)` trimmed with `TextTrimming.CharacterEllipsis` when `text.Width > room`, `room = colWidth - 2 * CellPadding`, numbers right-aligned against `left + colWidth - CellPadding`), `DrawHeader` / `DrawMarks` (key glyph from `_foreignKeyColumns`, `b.Muted`), `HeaderHit`, `SetHover` (header only), `OnPointerPressed` (body first: right click -> `BodyMenuRequested`, left -> `SelectAt`, `e.ClickCount == 2` -> edit), `OnPointerMoved` (resize cursor: `new Cursor(StandardCursorType.SizeWestEast)` per move), `OnPointerExited`, `OnKeyDown` (`KeymapInput.Matches("grid.followForeignKey", ...)` raises `ForeignKeyRequested`), `MeasureColumns`, `ResolveBrushes` -> `GridBrushes` (`ResolveBrush("SquillAccentBrush")`...), `ForeignKeyColumns` (`IReadOnlySet<int>`), `PressedRow` / `PressedColumn`. No automation peer for cells. Tooltip precedent on a canvas: `Controls/PrivilegeMatrixCanvas.cs` `OnPointerMoved` (`ToolTip.SetTip(this, tip)`).
- `src/Squill.App.Avalonia/Views/QueryTabView.axaml.cs`: `ShowHeaderMarks()` (sets `canvas.ForeignKeyColumns`), `OnForeignKeyKey()` (`Ctrl+B`: one key -> command, several -> `ContextMenu` opened with `menu.Open(ResultGrid.Canvas)` at the pointer), `AddKeyItems(menu, result, row, column, referencedOnly)` (items escape `_` as `__`: Avalonia reads `_` as an access key, P21-42 defect).
- Brushes (both themes): `SquillAccentBrush`, `SquillAccentLineBrush`, `SquillAccentSoftBrush`.
- Tests: `tests/Squill.App.Avalonia.Tests/GridCopyMenuUiTests.cs` (headless canvas tests: `window.MouseDown`, `KeyPressQwerty`, `Ctrl_B_requests_the_foreign_key_jump_and_Ctrl_Shift_B_does_not`).

## Design decisions (final)
- Same behaviour, geometry, colours (`SquillAccentLineBrush` at rest, `SquillAccentSoftBrush` pill + `SquillAccentBrush` arrow on hover or while the menu is open), visibility rule (hovered row, active cell, `FollowMenuCell`), text room, auto-width change, hover economy, tooltip text, click-on-press rule and host logic as P21-119 (read its Design decisions; the values are not repeated here). Everything goes through P21-118's `GridFollowButton` and `ResultViewModel` members.
- **Canvas API** (Avalonia conventions): `IReadOnlySet<int> FollowColumns` (setter compares with `SetEquals`, re-measures unless user-resized, `InvalidateVisual()`), `Func<long, int, bool>? CanFollowCell`, `Func<long, int, string?>? FollowTip`, `event EventHandler<CellRequestedEventArgs>? FollowCellRequested` (new `CellRequestedEventArgs(long row, int column, Point anchor)` next to `ColumnMenuRequestedEventArgs`), `Point? FollowAnchor(long row, int column)`, `(long Row, int Column)? FollowMenuCell`.
- **Drawing** in `DrawCell` with `StreamGeometry` / `DrawLine` and one cached `Pen` per brush (created in `ResolveBrushes`, never per cell); `FollowColumns.Contains(col)` read once per column in `Render` and passed to `DrawCell`; the arrow centre snapped to `Math.Round(cx) + 0.5`.
- **Cursor**: one cached `new Cursor(StandardCursorType.Hand)` field (and cache the resize cursor the same way while touching that line).
- **Tooltip**: `ToolTip.SetTip(this, FollowTip(row, col))` when the hovered button changes, `null` when leaving it (`PrivilegeMatrixCanvas` precedent).
- **Click**: in `OnPointerPressed`, body branch, before the right-click test: left button on a button box -> `SelectAt(point, false)`, raise `FollowCellRequested`, `e.Handled = true`, return (no capture, no `_selecting`, no edit on `ClickCount == 2`).
- **Host**: `FollowAt(long row, int column, Point anchor)` as in P21-119; the choice menu is a `ContextMenu` whose `MenuItem`s are created in code with `Header = ResultViewModel.FollowChoiceText(choice).Replace("_", "__")`, opened with `PlacementTarget = ResultGrid.Canvas`, `Placement = PlacementMode.Bottom` and `PlacementRect = new Rect(anchor.X, anchor.Y - GridFollowButton.Width, GridFollowButton.Width, GridFollowButton.Width)` (`PlacementRect` and `Placement` exist on Avalonia 12 `ContextMenu`; check against the package and, if not, keep `Open(ResultGrid.Canvas)` at the pointer and record it). `FollowMenuCell` cleared on `Closed`. `OnForeignKeyKey()` calls `FollowAt` with `FollowAnchor(...)`; `AddKeyItems` loses its `referencedOnly` parameter. `ShowHeaderMarks()` sets `FollowColumns`, `CanFollowCell`, `FollowTip` (cleared without a grid result).
- **Docs**: README, in the foreign key line of the grid section (today: "A column that is a foreign key shows a key glyph in its header. `Ctrl+B` on a cell ..."), add: "A cell whose key can be followed shows a small arrow at its right edge on the hovered row and on the active cell: click it to open the referenced row (a short menu when the column belongs to several keys); `Ctrl+B` does the same from the keyboard." `CHANGELOG.md` under `## [Unreleased]`, `### Added`: "Grid, both heads: a small arrow button inside foreign key cells opens the referenced row (a menu when the column belongs to several keys); `Ctrl+B` does the same."

## Out of scope
- WinUI (P21-119), the referencing direction (context menu only, see P21-118), a grid automation peer, `Ctrl+click`, Tab focus stops on buttons, changes to the context menu items.

## Tasks
- [x] Headless tests first, `tests/Squill.App.Avalonia.Tests/GridFollowButtonUiTests.cs` (style of `GridCopyMenuUiTests`, a two-column source, `FollowColumns = {1}`, `CanFollowCell = (r, c) => r != 2`, `FollowTip = (r, c) => "tip " + r`):
  - a press inside the button box of row 0, column 1 raises `FollowCellRequested` with (0, 1), the anchor at the box's bottom-left, and makes (0, 1) the active cell; no capture is left (a following `MouseMove` does not extend the selection);
  - a press on the text part of the same cell selects it and raises nothing; a press at the button position on row 2 (cannot follow) selects and raises nothing; a press on column 0 at the same x offset raises nothing;
  - after scrolling right and down (`ScrollX`, `ScrollY`), the box moves with the cell (hit at the new place, miss at the old one);
  - a pointer move over the button sets `ToolTip.GetTip(canvas)` to `"tip 0"`, a move off it sets `null`;
  - `Ctrl+B` still raises `ForeignKeyRequested` (existing test stays green).
- [x] Implement the canvas API, drawing, hover, tooltip, click, measure change and the host changes.
- [x] `KeymapKeyTests`, `LayoutOverlapTests`, `ThemeLookupScanTests` and `GridCopyMenuUiTests` stay green.
- [x] AOT publish (`eng/check-aot-warnings.ps1 -Head Avalonia`, baseline only) and start the published exe.
- [x] Drive on PostgreSQL exactly as P21-119 "Drive" (same scenario start, same `ventes.avoirs` script, same steps) with the language / theme pairs swapped: English + Dark, then French + Light. Context menus and tooltips are popups invisible to the capture tools (P20-19): check the choice menu and the tooltip through the headless tests and the view-model (the new tab opened, `FollowMenuCell`), and write `not driven (popup)` for their look. Read every PNG.
- [x] README and `CHANGELOG.md` lines (above).
- [x] Close the published exe, `rtk pwsh tools/visual/New-PostgresScenario.ps1 -Action Stop`, `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).
- Click and `Ctrl+B` driven on PostgreSQL in both languages and both themes (opened tab visible in the capture); popup looks covered by headless tests, each gap written `not driven (<why>)`.
- A grid without foreign keys repaints nothing on body mouse moves (code review of `OnPointerMoved`, as in P21-119).

## Risks
- **Hit-testing and DPI**: `e.GetPosition(this)` and `Render` share logical units; use `GridFollowButton.Box` for both, never a scale factor.
- **Opening a menu from a press handler**: the release that follows may close an Avalonia `ContextMenu` at once. If it does, raise `FollowCellRequested` on `OnPointerReleased` over the same button box (press and release on the same cell) and record the change in the Done notes.
- **Access keys**: an identifier with `_` in a `MenuItem.Header` loses the underscore unless doubled (P21-42).
- **Hover cost**: `InvalidateVisual()` only when the hovered row or button changes, and never on grids without follow columns.
- `Pen` / `Cursor` allocations per frame or per move add GC pressure while scrolling: cache them.

## Open points (defaults)
- None beyond P21-118 / P21-119.

## Suggested commit message
Follow a foreign key from a button inside the Avalonia grid cell

## Outcome
- Claims checked before coding: `DataGridCanvas`, `QueryTabView.axaml.cs`, brushes and P21-118 members match the card; `ContextMenu.Placement` / `PlacementRect` / `PlacementTarget` exist on Avalonia 12 and are used. No deviation in the design.
- Implemented as specified. Click acts on press and the release that follows did NOT close the `ContextMenu` (no change to `OnPointerReleased` needed). Pens and cursors are cached; `OnPointerMoved` touches nothing on grids without follow columns.
- Tests: `GridFollowButtonUiTests` (4 headless tests: press in the box, text part / row without key / other column, scroll, tooltip); the whole suite is green.
- AOT: `eng/check-aot-warnings.ps1 -Head Avalonia` OK (baseline only). That script publishes to a temp folder, so the exe was also published to the normal `publish` folder before driving.
- Driven on PostgreSQL 17 (podman, trust auth, `avoirs` loaded with `psql`), published AOT exe, 2160x1350 px capture (scale 1.5), English + Dark then French + Light. Seen and read: no button with the pointer away, muted button on the hovered row (numbers end before it), pill + accent + tooltip ("Open clients · id (Ctrl+B)" / "Ouvrir clients · id (Ctrl+B)"; the tooltip and the menu popups were in the capture, contrary to the card's expectation), click opens a tab on `ventes.clients` (`@p1`, row 10482), `avoirs.commande_id` button opens the two-item menu under the button with the button lit and the cell active, item 1 and item 2 (composite `id = @p1 AND client_id = @p2`) open `commandes` row 1 with no `42883`, click on the text part then `Ctrl+B` opens the menu, `Ctrl+B` on `avoirs.client_id` (composite only) opens the tab directly, `avoirs` row 2 (NULL keys) has no button, typing in the editor still works after following a key.
- not driven (no drag action): a narrow column (covered by `TextRoom` tests); not driven (scale): 100 / 125 / 200 % (driven at 150 %); not driven (time): live theme switch with the grid shown (brushes reset on `ActualThemeVariantChanged` as before), the hand cursor (not visible in the captures).
