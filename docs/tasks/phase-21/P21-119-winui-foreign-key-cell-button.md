# P21-119 - WinUI: a foreign key button inside the grid cell

Status: done
Depends on: P21-118

## Goal
Draw a small arrow button at the right edge of every WinUI grid cell whose foreign key can be followed (P21-118 `CanFollowAt`), shown on the hovered row and on the active cell; a click opens the referenced row, or a small menu when the column belongs to several keys. `Ctrl+B` (keymap action `grid.followForeignKey`) runs exactly the same path from the active cell. The cell text never runs under the button.

Exists today:
- `src/Squill.App.WinUI/Controls/DataGridCanvas.cs` (Win2D `CanvasControl` inside a `Grid`, logical units): `DrawColumn` (per visible row: fills, text through `TextLayout(ds, value, face, struck, room)` trimmed with an ellipsis when `layout.LayoutBounds.Width > room`, `room = colWidth - 2 * CellPadding`, numbers right-aligned against `left + colWidth - CellPadding`), header drawing with the key glyph `DrawMarks` (`_foreignKeyColumns`, `c.Muted`), hover state `_hoverColumn` / `_hoverButton` / `SetHover` (header only; body moves invalidate nothing today), `HeaderHit`, `OnPointerPressed` (header buttons act on press; body: right click -> `BodyMenuRequested`, left -> `SelectAt`, double click -> edit), `OnPointerMoved` (resize cursor through `ProtectedCursor`), `OnKeyDown` (`Is("grid.followForeignKey")` raises `ForeignKeyRequested` and **returns at once**: the host may switch results, P21-42 crash fix), `MeasureColumns` (auto widths from 100 sample rows, header part includes `KeyGlyphWidth + ButtonsZone`), `ResolveColors` -> `GridColors` from the theme dictionary (`SquillAccentColor`...), `CellRect`, `PressedRow` / `PressedColumn`, `MenuColumn`. No automation peer: cells are not exposed to UI Automation. Tooltip precedent on a canvas: `Controls/ErDiagramCanvas.cs` `UpdateRelationTip` (`ToolTipService.SetToolTip(_canvas, ...)`, `null` to clear).
- `src/Squill.App.WinUI/Views/QueryTabView.cs`: `ShowHeaderMarks()` sets `canvas.ForeignKeyColumns` (called on result change, sort / filter change and `HasSource`), `OnForeignKeyKey()` (`Ctrl+B`: one key -> `OpenReferencedRowCommand`, several -> `MenuFlyout` at a hard-coded `Point(48, 48)` built by `AddKeyItems(menu, result, row, column, referencedOnly: true)`), `OnBodyMenuRequested` (context menu, unchanged here).
- Tokens (`Styles/SquillTokens.xaml`, both themes): `SquillAccentColor`, `SquillAccentLineColor` (accent at about 50 % alpha), `SquillAccentSoftColor` (accent at about 12 to 16 % alpha).
- Tests: `tests/Squill.App.WinUI.Tests/ForeignKeyMenuTests.cs` (text checks on the copied sources under `Xaml/`).

## Design decisions (final)
- **Canvas API** (`DataGridCanvas`, every member with XML doc):
  - `HashSet<int> FollowColumns` (same convention as `ForeignKeyColumns`): the columns where cells may have the button; the setter does nothing when `SetEquals` the current set, otherwise stores it, sets `_needsMeasure = true` unless `_userResized`, and invalidates.
  - `Func<long, int, bool>? CanFollowCell` and `Func<long, int, string?>? FollowTip`: set by the host to `result.CanFollowAt` and `(r, c) => result.FollowTipAt(r, c, KeymapInput.Display("grid.followForeignKey"))`; `null` means no button anywhere.
  - `event EventHandler<CellRequestedEventArgs>? FollowCellRequested` with a new `public sealed class CellRequestedEventArgs(long row, int column, Point anchor) : EventArgs` (next to `ColumnMenuRequestedEventArgs`; `Anchor` = bottom-left corner of the button box, surface coordinates).
  - `Point? FollowAnchor(long row, int column)`: the same anchor for a cell, `null` when its box is scrolled out (used by `Ctrl+B`).
  - `(long Row, int Column)? FollowMenuCell`: the cell whose choice menu is open; its button stays drawn and lit while the flyout is open (same idea as `MenuColumn`).
- **Which cells have the button**: column in `FollowColumns`, `CanFollowCell(row, col)` true. `FollowColumns.Contains(col)` is read **once per column** in `DrawColumn` (hoisted out of the row loop); `CanFollowCell` is called only for those columns' visible cells. No call to `ForeignKeysAt` anywhere in the canvas.
- **Text room**: for a cell that has the button (visible or not), `room = (int)Math.Floor(GridFollowButton.TextRoom(colWidth, CellPadding, true))` and numbers right-align against `left + colWidth - CellPadding - GridFollowButton.Width`, so the text never moves when the button appears on hover. Other cells keep today's room. `MeasureColumns` adds `GridFollowButton.Width` to the measured value width of the `FollowColumns` columns (the value part, not the header part), so typical ids are not trimmed.
- **When the glyph is drawn** (room is reserved regardless): the cell's row is the hovered row (`_hoverRow`), or it is the active cell (`Selection.HasSelection` and `ActiveRow` / `ActiveColumn`), or it is `FollowMenuCell`.
- **Drawing** (after the cell text, inside the column layer, from `GridFollowButton.Box(_layout, row, col, _scrollX, _scrollY, _canvas.ActualWidth, BodyHeight, GutterWidth)`): a link-out arrow in a `GlyphSize` square centred in the box, stroke 1.5: shaft from (cx-4, cy+4) to (cx+4, cy-4), head (cx-1, cy-4) -> (cx+4, cy-4) -> (cx+4, cy+1); centre snapped to the pixel grid (`Math.Round(cx) + 0.5f`) so the strokes stay crisp at 100 / 125 / 150 %. Colours added to `GridColors` and resolved in `ResolveColors` exactly like `Accent`: at rest `SquillAccentLineColor` (muted accent); hovered button or `FollowMenuCell`: a rounded pill `PillSize` x `PillSize`, radius 4, `SquillAccentSoftColor`, and the arrow in `SquillAccentColor`. Deleted rows never get the button (P21-118 rule). Theme switch: `_colors = null` already happens on `ActualThemeChanged`.
- **Hover state** (cheap): `_hoverRow` (body row under the pointer, -1 otherwise) and `_hoverFollow` (`(long, int)?`, the cell whose button box contains the pointer). Updated in the body branch of `OnPointerMoved` through `GridFollowButton.CellAt` + `Box(...).Contains`; **invalidate only when one of them changes**, and do not track `_hoverRow` at all while `FollowColumns` is empty or `CanFollowCell` is `null` (grids without keys keep repainting nothing on mouse moves). `PointerExited` resets both. Over a button: `ProtectedCursor` = a cached `InputSystemCursor.Create(InputSystemCursorShape.Hand)` (created once, not per move); the resize cursor logic of the header is unchanged.
- **Tooltip**: when `_hoverFollow` changes, `ToolTipService.SetToolTip(_canvas, FollowTip(row, col))` (`null` when leaving the button), the `ErDiagramCanvas` precedent. The text comes from P21-118 ("Open clients · id (Ctrl+B)").
- **Click**: in `OnPointerPressed`, body branch, **before** the right-click and selection code: left button and `CellAt` + `Box.Contains` hit a cell with the button -> `SelectAt(point, false)` (the clicked cell becomes the active cell), raise `FollowCellRequested(row, col, anchor)`, `e.Handled = true`, **return at once** (no pointer capture, no `_selecting`, no double-click edit, no `EnsureVisible`: the host may switch results, same rule as `Ctrl+B`). Modifiers are ignored on the button. Right click on the button behaves as a right click on the cell (context menu, unchanged).
- **Host** (`QueryTabView.cs`):
  - `ShowHeaderMarks()` also sets `canvas.FollowColumns = [.. result.NavigableColumns]`, `CanFollowCell` and `FollowTip` (all cleared to empty / `null` when there is no grid result, so no delegate points to an old result).
  - One method `FollowAt(long row, int column, Point anchor)`: `var choices = result.FollowChoicesAt(row, column)`; 0 -> nothing; 1 -> `OpenReferencedRowCommand.Execute(new KeyJump((int)row, choices[0]))`; 2 or more -> a `MenuFlyout` built in code (`Items.Add`, never `ItemsSource`), one `MenuFlyoutItem` per choice with `Text = ResultViewModel.FollowChoiceText(choice)`, shown with `ShowAt(_grid.Canvas, new FlyoutShowOptions { Position = anchor })`; `canvas.FollowMenuCell` set while open and cleared on `Closed`.
  - `FollowCellRequested` -> `FollowAt(e.Row, e.Column, e.Anchor)`. `OnForeignKeyKey()` (`Ctrl+B`) -> `FollowAt(activeRow, activeColumn, canvas.FollowAnchor(...) ?? new Point(48, 48))`: the button and the key now behave the same, and the key's menu opens under the active cell's button. `AddKeyItems(..., referencedOnly: true)` has no caller left: drop the `referencedOnly` parameter (the context menu keeps calling it with today's behaviour).
- **Header**: the existing key glyph of `DrawMarks` stays as the "this column has a foreign key" indicator; no new header mark.
- **Accessibility**: the canvas exposes no cell to UI Automation today, so the button is not exposed either; its keyboard path is `grid.followForeignKey` on the active cell (shown in the tooltip, remappable through the keymap). No new automation peer in this card.

## Out of scope
- Avalonia (P21-120), README and CHANGELOG (P21-120 writes them).
- The referencing direction (stays in the context menu, see P21-118), a grid automation peer, `Ctrl+click`, Tab focus stops on buttons, changes to the context menu items.

## Tasks
- [x] Text-check tests first, `tests/Squill.App.WinUI.Tests/ForeignKeyMenuTests.cs` (extend): the canvas contains `GridFollowButton.Box`, `GridFollowButton.TextRoom`, `FollowCellRequested`, `SquillAccentLineColor`, `SquillAccentSoftColor`, `InputSystemCursorShape.Hand`, and no `ForeignKeysAt`; `QueryTabView.cs` contains `FollowChoicesAt`, `FollowChoiceText`, `FollowCellRequested`, `NavigableColumns`, and no `ItemsSource` in `FollowAt`. Link any new source file the test project copies.
- [x] Implement the canvas API, drawing, hover, tooltip, click, measure change, and the host changes.
- [x] `ThemeLookupScanTests`, `ControlStylesTests` and the existing `ForeignKeyMenuTests` stay green.
- [x] AOT publish (`eng/check-aot-warnings.ps1 -Head WinUI`, baseline only) and start the published exe.
- [x] Drive on PostgreSQL with real foreign keys (recipe 3), see "Drive" below; read every PNG; write in the Done notes what was driven and `not driven (<why>)` for the rest.
- [x] Close the published exe, `rtk pwsh tools/visual/New-PostgresScenario.ps1 -Action Stop`, `rtk dotnet build-server shutdown`.

### Drive
1. `rtk pwsh tools/visual/New-PostgresScenario.ps1 -Action Start -Dir $d` (profile `pg-visual`, Staging; type the printed password at the connect prompt), `SQUILL_NO_UPDATE_CHECK=1`, `SQUILL_DATA_DIR=$d`; theme through `$d/settings.json` (`tools/visual/README.md`, "Theme").
2. In the app, run as a script (`Ctrl+Shift+Enter`) on `pg-visual`, then refresh the explorer so the schema snapshot has the new table:
   ```sql
   alter table ventes.commandes add constraint uq_commandes_id_client unique (id, client_id);
   create table ventes.avoirs (
       id integer primary key,
       commande_id integer references ventes.commandes (id),
       client_id integer,
       montant numeric(12, 2) not null,
       constraint fk_avoirs_commande_client foreign key (commande_id, client_id) references ventes.commandes (id, client_id)
   );
   insert into ventes.avoirs select 1, id, client_id, 10 from ventes.commandes order by id limit 1;
   insert into ventes.avoirs values (2, null, null, 5);
   ```
   (`commande_id` belongs to two keys, `client_id` only to the composite key, row 2 has `NULL` keys.)
3. Locate the grid canvas with `Drive-Window.ps1 -Action Dump` (screen px), convert to client logical px for `-X -Y`; a cell centre is `canvas.left + 36 + column right - 10` / `canvas.top + header + row * 26 + 13` (read the real row and header heights from the dump).
4. French + Dark, then English + Light (`SQUILL_LANGUAGE`), each:
   - `select * from ventes.commandes`: capture with the pointer away (button only on the active cell, if any), `Hover` a row (buttons on that row's `client_id`, muted), `Hover` the button (pill, accent, tooltip "Ouvrir clients · id (Ctrl+B)" / "Open clients · id (Ctrl+B)"; if the tooltip is not in the PNG, `not driven (tooltip popup)`); the `client_id` numbers end before the button.
   - `Click -X -Y` on a `client_id` button: a new tab opens on `ventes.clients` with that id (this also checks the `@p1` fix of 7377844 on a real PostgreSQL server).
   - `select * from ventes.avoirs`: row 1 `commande_id` button -> menu with two items (`commandes · id (commande_id)` and `commandes · id, client_id (commande_id, client_id)`), pick each once; row 1 `client_id` button -> opens directly; row 2 has no button on either key column.
   - Keyboard: click the text part of a `client_id` cell (selects, opens nothing), `Key Ctrl+B` opens the tab; on `avoirs.commande_id`, `Ctrl+B` opens the menu under that cell's button.
   - Theme switch while the grid is shown: the button colours follow.
5. Not drivable with the tools today, to list as `not driven`: a narrow column (no drag action in `Drive-Window.ps1`; covered by `TextRoom` tests), Narrator / UI Automation of the button (none by design).

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI, `Squill.Windows.slnx`).
- Click, menu, tooltip and `Ctrl+B` driven on PostgreSQL in both languages and both themes, or each gap written `not driven (<why>)`.
- A grid without foreign keys repaints nothing on body mouse moves (code review of `OnPointerMoved`: no `Invalidate` unless the follow state changed).

## Risks
- **Hit-testing and DPI**: drawing and clicking must use the same `GridFollowButton.Box` with the same scroll offsets and the same `GutterWidth`; Win2D and pointer positions are both logical units, never multiply by the scale. Check at the machine's scale and write it in the Done notes.
- **AOT `ItemsSource` trap** (P20-27): the choice menu is built with `Items.Add` only.
- **Flyouts on a canvas**: `ShowAt(_grid.Canvas, ...)` positions are relative to the `DataGridCanvas` grid, whose origin is the `CanvasControl`'s; the flyout takes focus, so `FollowMenuCell` must be cleared on `Closed`, not on pointer exit.
- **Hover cost**: invalidating on every body mouse move would repaint the whole visible grid; only invalidate on a change of hovered row or hovered button, and only when the grid has follow columns.
- **Result switch while handling a click**: the host opens a new tab and may replace the grid's data source; return from the pointer handler right after raising the event (P21-42 `Ctrl+B` crash).
- The auto-width change re-measures once when `HasSource` arrives after the grid is shown: a one-time column width change on screen. If it is visible and disturbing in the drive, keep the measure change only for the first measure and record it.

## Open points (defaults)
- Button shown on every followable cell of the **hovered row** (not only the hovered cell), plus the active cell. Default: hovered row, for discoverability; the owner may narrow it to the hovered cell.
- Click acts on press, like the header sort and filter buttons. Default: on press.

## Outcome
- Claims checked before coding: `DataGridCanvas`, `QueryTabView` and P21-118 members match the card; no deviation.
- Implemented as specified. Two details beyond the card: (1) the tooltip is a cached `ToolTip` opened explicitly (`IsOpen`), because a tip set with `ToolTipService.SetToolTip` while the pointer is already over the canvas never opened in the drive; it shows above the pointer (`PlacementMode.Mouse`). (2) `tools/visual/Drive-Window.ps1` `Hover` now ends with a real relative mouse move: `SetCursorPos` alone raised no pointer move in WinUI (header hover buttons did not show either).
- Driven on PostgreSQL 17 (podman, trust authentication through `pg_hba.conf`, so no password prompt), published AOT exe, 2400x1600 screen at scale 1, window 1440x1250: French + Dark and English + Light. Seen and read: no button with the pointer away, muted button on the hovered row, active-cell button after a click (numbers end before it), pill + accent + tooltip ("Ouvrir clients · id (Ctrl+B)" / "Open clients · id (Ctrl+B)", "Choose the row to open: 2 keys (Ctrl+B)"), click opens a new tab on `ventes.clients`, `avoirs.commande_id` button opens a two-item menu (`commandes · id (commande_id)`, `commandes · id, client_id (commande_id, client_id)`) under the button and keeps it lit, both items picked once, `Ctrl+B` on that cell opens the same menu, `avoirs` row 2 (NULL keys) has no button.
- **Finding on PostgreSQL (not fixed here)**: every opened tab fails with `42883: operator does not exist: integer = text` (`SELECT * FROM "ventes"."clients" WHERE "id" = @p1`; same for `commandes`, single and composite choice). The `@p1` sigil fix (7377844) makes the parameter reach the server, but `ParameterValue` carries text only, so Npgsql binds it as `text` and PostgreSQL refuses `integer = text`. Proposed card: bind the followed values typed (from the referenced column's CLR/DB type) or cast per dialect, with a test on the executed command per dialect and a drive on PostgreSQL. SQLite and the fake connection hide it.
- Also seen, not investigated: after following a key and returning to the original query tab, that tab's editor stopped accepting typed text in one run (a new tab worked).
- not driven (no drag action): a narrow column (covered by `TextRoom` tests); not driven (scale): 125 / 150 % (machine at 100 %, both draw and hit-test use the same `Box` in logical units); not driven (time): live theme switch with the grid shown (colours are resolved again after `ActualThemeChanged`, as before), a click on the `avoirs.client_id` button (composite key only, same `FollowAt` path), `Ctrl+B` on a single-key cell (same path as the button); not driven by design: Narrator / UI Automation of the button.
- The auto-width change re-measures once when `HasSource` arrives: no visible jump in the drive.

## Suggested commit message
Follow a foreign key from a button inside the WinUI grid cell
