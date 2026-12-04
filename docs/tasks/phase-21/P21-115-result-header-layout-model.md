# P21-115 - Presentation: result header collapse rule, row count and pending texts

Status: done
Depends on: P21-112

## Goal
First card of the result header redesign approved by the owner on 2026-12-04 (P21-115 -> P21-116 -> P21-117). The header above a query result moves from one cramped row to two stacked rows plus the filter row, and it must **never wrap a label onto a second line**: when the width is short it degrades in a fixed order. This card builds the shared, UI-free part: the pure rule that picks the collapse level from measured widths, the new texts (row count, pending changes, editable / read-only status, button labels) and the two "can delete / can revert" reads the dimmed buttons need. No head code changes here.

Exists today:
- One header row per head. WinUI `src/Squill.App.WinUI/Views/QueryTabView.cs`, `BuildResultsHeader()` (32 px, padding 8): result chips `_resultTabs` in a horizontal `ScrollViewer`, the marker `_marker` / `_markerText` (text from `EditBarFormat.Marker`, `src/Squill.App.WinUI/Views/EditBarFormat.cs`), then `tools` = `_showGrid` / `_showChart` toggles, `_rowTools` (icon-only `_addRow`, `_deleteRows`, `_revertRows`, tooltips `results.addRow` / `results.deleteRows` / `results.revertRows`), `_exportButton` (MenuFlyout CSV / JSON). Avalonia `src/Squill.App.Avalonia/Views/QueryTabView.axaml` (`ResultsPanel` row 0: `ViewToggle` with `GridToggle` / `ChartToggle`, `RowTools` with `AddRow` / `DeleteRows` / `RevertRows`, `ExportButton`, `ResultTabs` ListBox, `Marker` / `MarkerText`) and `QueryTabView.axaml.cs` (`ShowChartMode`, `ShowEditBar`, `OnAddRow` ...).
- Below it: the filter row (`FilterBar`, WinUI `Views/FilterBar.cs`, Avalonia `Views/FilterBar.axaml(.cs)`: `+ Filtre`, filter chips, the search box with its `grid.find` keymap chip), then the commit bar `_editBar` / `EditBar` (pending count, detail, Preview SQL / Annuler / Valider), shown only with pending changes.
- Texts: `results.editable` ("Modifiable · clé primaire {0}"), `results.readOnly` ("Lecture seule · {0}", reasons `query.readOnly.<code>` from P21-112 and `results.readOnly.filtered`), `results.pendingChanges.one/other`, `chart.grid` / `chart.chart`, `results.export`, `results.filter.search.placeholder`.
- `ResultViewModel.CountText` (`src/Squill.Presentation/Query/ResultViewModel.cs`, `UpdateHeader`) is the bare count ("2", "1 000+"), and `Header` appends a hard-coded English `rows`.
- Precedent for a degrade loop: both heads' `LayoutToolbar()` (editor toolbar, levels 0 ... 5, measured in the loop). The new rule is the same idea, but pure and in Presentation.

## Design decisions (final)
- **New file `src/Squill.Presentation/Query/ResultHeaderLayout.cs`**:
  - `public enum ResultHeaderLevel { Full, NoSecondaryText, CompactViewTools, CompactEditButtons, CompactViewToggle, Overflow }` (values 0 ... 5, in this order: each level keeps every step of the levels before it).
    - `NoSecondaryText`: the pending-changes text and the primary-key text are hidden.
    - `CompactViewTools`: Search and Export are icon-only (tooltip = label).
    - `CompactEditButtons`: Add row, Delete, Revert are icon-only (same icons, same order, tooltip = label + shortcut).
    - `CompactViewToggle`: the Grid | Chart segmented control shows icons only.
    - `Overflow`: Export moves into the view row's "..." menu; Delete and Revert move into the edit row's "..." menu (Add row stays as an icon). Nothing else moves. If even this does not fit, the rows clip on the right; they never wrap.
  - `public sealed record ResultHeaderWidths(double Chip, double ToggleFull, double ToggleCompact, double SearchFull, double SearchCompact, double ExportFull, double ExportCompact, double More, EditRowWidths? Edit)` and `public sealed record EditRowWidths(double Status, double KeyText, double Separator, double ButtonsFull, double ButtonsCompact, double AddCompact, double Pending)`. Every value is the head-measured desired width of one group **including its own inner spacing**; `Chip` is the selected result chip only (other chips scroll); `More` is the "..." button. `Edit` is `null` when the edit row is hidden **or read-only** (a read-only row holds the status and a trimmed reason, it never forces a level).
  - Constants shared by both heads: `HorizontalPadding = 16`, `VerticalPadding = 10`, `ItemSpacing = 12`.
  - `public static double ViewRowWidth(ResultHeaderWidths widths, ResultHeaderLevel level)` and `public static double EditRowWidth(EditRowWidths widths, ResultHeaderLevel level)`: `2 * HorizontalPadding` + the visible groups at that level + `ItemSpacing` between adjacent visible groups (the flexible space counts as one `ItemSpacing`). View row groups: Chip, Toggle (compact from `CompactViewToggle`), then Search (compact from `CompactViewTools`) and Export (compact from `CompactViewTools`; replaced by `More` at `Overflow`). Edit row groups: Status, KeyText (gone from `NoSecondaryText`), Separator, Buttons (`ButtonsCompact` from `CompactEditButtons`; `AddCompact + ItemSpacing + More` at `Overflow`), Pending (gone from `NoSecondaryText`).
  - `public static ResultHeaderLevel Choose(double available, ResultHeaderWidths widths)`: the first level from `Full` to `CompactViewToggle` at which the view row and (when `Edit` is not null) the edit row both fit (`width <= available`); otherwise `Overflow`. `available <= 0` or `NaN` returns `Full` (not laid out yet).
  - The heads round every measured width up (`Math.Ceiling`) before building the record, so sub-pixel text never wraps on an exact fit. Widths are measured with the texts of the current language (no pixel threshold in code), so French, whose labels are longer, collapses earlier at the same window width.
- **Texts** (both catalogs, in `UiTextCatalogEn.cs` / `UiTextCatalogFr.cs`):
  - `results.rowCount.one` / `.other`: "{1} row" / "{1} rows", "{1} ligne" / "{1} lignes" (`{0}` is the count used by the plural rule, `{1}` the grouped text with the `+` of a truncated result).
  - `results.pendingNone`: "No pending changes" / "Aucune modification en attente"; N > 0 reuses `results.pendingChanges`.
  - `results.header.editable`: "Editable" / "Modifiable"; `results.header.readOnly`: "Read-only" / "Lecture seule"; `results.header.primaryKey`: "primary key: {0}" / "clé primaire : {0}" (French typographic space before the colon, as the owner wrote it).
  - Button labels: `results.header.addRow` "Add row" / "Ajouter une ligne", `results.header.delete` "Delete" / "Supprimer", `results.header.revert` "Revert" / "Annuler". Search reuses `results.filter.search.placeholder`, Export reuses `results.export`, Grid / Chart reuse `chart.grid` / `chart.chart`. The long `results.deleteRows` / `results.revertRows` texts stay as the tooltips.
  - `results.header.more`: "More actions" / "Plus d'actions" (tooltip and automation name of the "..." buttons).
  - The old `results.editable` and `results.readOnly` keys stay until P21-117 (both heads use them until then).
- **`ResultViewModel.CountText`** becomes `UiText.FormatPlural("results.rowCount", (int)Math.Min(rowCount, int.MaxValue), DisplayFormat.Count(rowCount) + (truncated ? "+" : ""))` ("2 lignes", "1 000+ lignes"); `Header` becomes `$"{Title} ({CountText}){(HasPendingChanges ? " *" : "")}"` (drops the hard-coded English "rows").
- **New static helper `src/Squill.Presentation/Query/ResultHeaderText.cs`** (both heads call it, no UI type): `Pending(int count)` ("Aucune modification en attente" for 0, else `results.pendingChanges`), `PrimaryKey(IReadOnlyList<string> keyColumns)` (`results.header.primaryKey` with the columns joined by ", "), `WithShortcut(string label, string gesture)` (returns `label` when `gesture` is empty, else `"{label} ({gesture})"`, the format the WinUI toolbar already uses in `FormatTip`).
- **`GridEditController`** (`src/Squill.Presentation/Editing/GridEditController.cs`) gains `public bool CanDeleteSelectedRows` (the selection covers at least one row that is not already deleted) and `public bool CanRevertSelectedRows` (at least one selected row has a `RowState` other than `Unchanged`, read through `EditableGridDataSource.GetRowState`, the same rows `SelectedRows()` returns). Pure reads; the heads re-read them on `GridSelection.Changed` and on the editor's `PropertyChanged` (no new event).

## Out of scope
- Any head change (P21-116 WinUI, P21-117 Avalonia), the commit bar, new keymap actions (Revert has no shortcut today and gets none), filter or chart features.

## Tasks
- [x] Tests first, `tests/Squill.Presentation.Tests/Query/ResultHeaderLayoutTests.cs`: each threshold (a width 1 px below / exactly at the needed width of each level), `Edit == null` ignores the edit-row-only levels, read-only behaves as `Edit == null`, monotonic (a wider `available` never gives a higher level, checked over a range), `Overflow` when nothing fits, `available <= 0` gives `Full`, the same `available` gives a higher level with French-sized widths than with English-sized ones, `ViewRowWidth` / `EditRowWidth` sums per level (spacing counted once per gap).
- [x] Tests for `ResultHeaderText` (pending 0 / 1 / 5 in both languages with `UiText.Override`, primary key with one and two columns, `WithShortcut` with and without a gesture) and for `CountText` / `Header` (1 row, 2 rows, truncated, French and English); update the existing tests that asserted the bare count.
- [x] Tests for `CanDeleteSelectedRows` / `CanRevertSelectedRows` in `tests/Squill.Presentation.Tests/Editing/` (no selection, unchanged rows, a modified row, an inserted row, an already deleted row).
- [x] Implement; both catalogs; catalog parity, used-keys and string scanner green (new keys used only by the heads print as "unused" warnings until P21-116, which is expected).
- [x] XML doc on every new public type and member (grep check).

## Acceptance criteria
- Recipe 2 acceptance ([recipe.md](recipe.md)); `ResultHeaderLayoutTests` cover every level boundary.

## Risks
- The heads must measure the same groups the rule sums, or a level that "fits" still overflows: the record fields and their XML doc are the contract; each field's doc says exactly what the head measures.
- `FormatPlural` takes an `int`; a result above `int.MaxValue` rows uses the clamped value only for the plural choice, the displayed number comes from `DisplayFormat.Count`.

## Open points (defaults)
- "Annuler" for Revert (owner's label) is also the French label of the commit bar's Discard button (`results.cancel`); both are visible while changes are pending. Default: keep the owner's label, the tooltip (`results.revertRows`, "Annuler les modifications des lignes sélectionnées") disambiguates; the owner may rename one later.

## Suggested commit message
Add the result header collapse rule and its texts to Presentation

## Outcome
Card claims checked against the code: header layout, `CountText` / `Header`, existing keys and `SelectedRows()` are as described. Two deviations, both forced by the code:
- `EditRowWidth` takes a third parameter `more` (the width of the "..." button): the card's `EditRowWidths` has no `More` field but the Overflow level needs it. `Choose` passes `ResultHeaderWidths.More`.
- Making `CountText` the long plural text ("1 ligne") clipped the count chip in the Avalonia head (`LayoutOverlapTests`, French 720x600). Added `ResultViewModel.CountShort` (the old bare count) and pointed the two heads' result chip at it (`QueryTabView.axaml`, WinUI `ShowCount`); P21-116 / P21-117 replace the chip and may drop it. `CanDeleteSelectedRows` / `CanRevertSelectedRows` reuse `SelectedRows()`, so a whole-column selection counts only the active row.
Tests: `ResultHeaderLayoutTests`, `ResultHeaderTextTests`, `CanDeleteAndCanRevert_...`, `CountText_IsTheLoadedRowCount`; both slnx green (5557 and 5715 passed, 0 failed), 0 warnings.
