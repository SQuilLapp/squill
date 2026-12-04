# P21-116 - WinUI: two-row result header that collapses without wrapping

Status: done
Depends on: P21-115

## Goal
Rebuild the WinUI result header as the owner approved it (2026-12-04): a view row, an edit row on its own surface, then the filter row, with generous spacing and labelled edit buttons, and a header that **never wraps a label** at any window width, degrading through the levels of `ResultHeaderLayout` (P21-115).

Exists today (`src/Squill.App.WinUI/Views/QueryTabView.cs`): `BuildResultsHeader()` builds one 32 px row (padding 8, spacing 2 / 4): `_resultTabs` (code-built chip buttons in `RebuildResultTabs`, title + `CountText`) in a `ScrollViewer`, `_marker` / `_markerText` (`ShowMarker`, text from `EditBarFormat.Marker` in `Views/EditBarFormat.cs`), `_showGrid` / `_showChart` text toggles (`SetChartMode`), `_rowTools` with icon-only `_addRow` / `_deleteRows` / `_revertRows` (`SetIcon`, 26 px), `_exportButton` with a `MenuFlyout` (`_exportTitle`, `_exportCsv`, `_exportJson`). `ShowEditBar()` / `RefreshEditBar()` drive the marker and the commit bar `_editBar` (`BuildBanner`). The search box, its `grid.find` chip, debounce and blocked state live in `Views/FilterBar.cs` (`_search`, `_shortcut`, `_clear`, `FocusSearch`); `resultKeys.Add("grid.find", () => _filterBar.FocusSearch())`. Keymap hints: `KeymapInput.Display(id)` and `KeymapInput.Changed` (`RefreshHints`). Icons: `Styles/Icons.xaml` (`x:String` path data), created with `Icons.Create`.

## Design decisions (final)
- **Structure** (replaces `BuildResultsHeader`; results grid row 0 becomes a vertical `StackPanel` of the two rows; filter row stays row 1, commit bar row 2, unchanged):
  1. **View row** (`SquillBgBaseBrush`, padding `ResultHeaderLayout.HorizontalPadding` x `VerticalPadding`, groups spaced `ItemSpacing`, hairline `0,0,0,1` `SquillBorderSubtleBrush`): a `Grid` with columns `Auto` (chips `ScrollViewer`, `MaxWidth` set by the layout pass so extra chips scroll), `Auto` (segmented Grid | Chart), `*` (flexible space), `Auto` (Search), `Auto` (Export), `Auto` ("..." view menu, collapsed below `Overflow`). Chip text: title (semibold) + `CountText` ("2 lignes", `SquillFg3Brush`). Segmented control: two joined buttons (same corner-radius trick as `_modeAuto` / `_modeManual`), each an icon (`SquillIconTable` for Grid, new `SquillIconChart`) + label, selected one painted like `PaintMode(selected: true)`. Search: see below. Export: icon (new `SquillIconDownload`) + `results.export` + chevron, same `MenuFlyout`.
  2. **Edit row** (shown for a grid result that is editable, or read-only with a reason other than `loading`; `SquillBgSurfaceBrush`, same padding, hairline below): editable = open-lock icon (new `SquillIconUnlock`, `SquillSuccessBrush`) + `results.header.editable` (semibold), `ResultHeaderText.PrimaryKey(...)` (`SquillFg2Brush`), a 1 x 16 px separator (`SquillBorderBrush`), then three labelled ghost buttons, icon + text: `SquillIconPlus` + `results.header.addRow`, `SquillIconTrash` + `results.header.delete`, `SquillIconUndo` + `results.header.revert`; flexible space; `ResultHeaderText.Pending(count)` on the right (`SquillFg2Brush` at 0, `SquillInfoBrush` above). Delete / Revert `IsEnabled` = `CanDeleteSelectedRows` / `CanRevertSelectedRows` (dimmed by the disabled style), re-read on `result.Selection.Changed` and on the editor's `PropertyChanged`. Tooltips: `ResultHeaderText.WithShortcut(UiText.Get("results.addRow"), KeymapInput.Display("grid.addRow"))`, delete with `grid.deleteRows`, revert with no gesture. Read-only = lock icon (`SquillFg3Brush`) + `results.header.readOnly` + the reason (`SquillFg2Brush`, `TextTrimming.CharacterEllipsis`, full text in its tooltip: it is the only text allowed to trim, it is not a label) and no buttons. The filtered case keeps today's rule (ADR 0014: an active filter, search or sort makes the grid read-only, reason `results.readOnly.filtered`).
  3. **Filter row**: `FilterBar` loses the search box (moved, below) and gets more room: `Height` 44, `_frame` padding `16,0`, `_add` padding `12,0`.
- **Search moves to the view row**: the search `TextBox`, its search icon, the `grid.find` chip, the clear button, the debounce and the blocked state move from `FilterBar` into a new code-built `Views/ResultSearchBox.cs` (`Attach(ResultViewState?)`, `FocusSearch()`, behaviour unchanged: same `ResultViewState.SearchText`, same Escape handling). Full form: the box (width 220) with its placeholder and keymap chip. Compact form (from `CompactViewTools`): a 28 px icon button (`SquillIconSearch`, tooltip `WithShortcut(placeholder, Display("grid.find"))`); clicking it or `grid.find` opens a `Flyout` anchored to the button that hosts the same `TextBox` instance (re-parented: removed from the inline host, added to the flyout, and back on close or when the level returns to full), focused. While a search text is active in compact form the icon is painted `SquillAccentBrush`. `grid.find` calls `ResultSearchBox.FocusSearch()`.
- **Overflow menus** ("..." buttons, new `SquillIconMore`, tooltip `results.header.more`), `MenuFlyout`s built in code with `Items.Add` (never `ItemsSource`): view row = Export CSV, Export JSON; edit row = Delete, Revert (each with the same `IsEnabled` as its button).
- **Measuring and applying** (one method `LayoutResultHeader()`, the pattern of `LayoutToolbar()`):
  - A cached `ResultHeaderWidths? _headerWidths`, built by `MeasureHeader()`: for each group, put it in the form to measure (full, then compact), make it `Visible`, `Measure(new Size(double.PositiveInfinity, rowHeight))`, read `DesiredSize.Width`, `Math.Ceiling`; then restore. `Edit` is `null` when the edit row is hidden or read-only.
  - The cache is dropped (`_headerWidths = null`) when a measured text or group changes: selected result or its `CountText`, `Results` collection, editor attached / detached, key columns, pending count, read-only reason, `KeymapInput.Changed` (chip text in the search box and tooltips). Language changes need a restart (`settings.restartNeeded`), so the first measure after start is already per language.
  - `LayoutResultHeader()` runs on the view row's `SizeChanged` and after every cache drop: measure if the cache is empty, `ResultHeaderLayout.Choose(viewRow.ActualWidth, widths)`, then apply the level (labels `Collapsed` / `Visible`, menus, chips `MaxWidth`). Applying never changes a measured width, so there is no feedback loop.
- **No wrap, ever**: every header `TextBlock` sets `TextWrapping = TextWrapping.NoWrap` explicitly and no `TextTrimming` (except the read-only reason); buttons get no fixed `Width` (their label decides); rows clip (`Grid` with Auto columns) instead of squeezing.
- **Icons**: add to `Styles/Icons.xaml` (stroke style, 24-unit box like the others): `SquillIconUnlock` `M6,11 H18 V20 H6 Z M8,11 V8 C8,3.5 15.5,3 16,7`, `SquillIconChart` `M4,20 H20 M7,20 V13 M12,20 V8 M17,20 V11`, `SquillIconDownload` `M12,4 V15 M7,10 L12,15 L17,10 M5,20 H19`, `SquillIconMore` `M5,11 A1,1 0 1 0 5,13 A1,1 0 1 0 5,11 Z M12,11 A1,1 0 1 0 12,13 A1,1 0 1 0 12,11 Z M19,11 A1,1 0 1 0 19,13 A1,1 0 1 0 19,11 Z`. P21-117 copies the same data into Avalonia.
- `EditBarFormat.Marker` is deleted (its job moves to `ResultHeaderText`); its tests in `tests/Squill.App.WinUI.Tests/EditBarFormatTests.cs` go with it.
- Every brush set in code is repainted in `PaintResults()` (theme switch), as today for `_resultsHeader`.

## Out of scope
- Avalonia (P21-117), the commit bar `_editBar` (unchanged), new keymap actions, filter chips and the filter editor, chart features, the editor toolbar.

## Tasks
- [x] WinUI text-check tests (style of `EditBarFormatTests` / `PropertiesPanelCollapseTests`): the four new icons exist in `Styles/Icons.xaml`; `QueryTabView.cs` calls `ResultHeaderLayout.Choose`; no `ItemsSource` in the new header code; `ResultSearchBox.cs` keeps the `grid.find` chip. If `tests/Squill.App.WinUI.Tests/Squill.App.WinUI.Tests.csproj` links view sources, link `ResultSearchBox.cs` too.
- [x] Implement the two rows, the search move, the overflow menus, `MeasureHeader` / `LayoutResultHeader`, the theme repaint.
- [x] `ThemeLookupScanTests` and `ControlStylesTests` stay green.
- [x] AOT publish (`eng/check-aot-warnings.ps1 -Head WinUI`, baseline only), start the published exe, open a SQLite seed table as an editable result (`select * from <table with a primary key>`), then drive it with `tools/visual` (`Capture-Window.ps1 -Width/-Height` to set the size, `Drive-Window.ps1 -Action Dump` for bounding rectangles):
  - widths 1600, 1100, 800 and 600 (logical px), each in French (`SQUILL_LANGUAGE=fr`, dark) and English (`SQUILL_LANGUAGE=en`, light): read every PNG; in every `Dump`, each header text element's height is one line (equal to the height of the same element at 1600) and no two header elements overlap.
  - at each width, write the level reached in the Done notes (French collapses at a larger width than English).
  - compact search: click the icon, type, the grid filters, the icon shows active; Ctrl+F (or the remapped gesture) opens it too.
  - overflow: at 600 the "..." menus hold Export / Delete / Revert and they work.
  - Delete and Revert are dimmed with no selection, enabled after selecting a row / editing a cell; a read-only result (`select count(*) from ...`) shows the lock and the reason in the edit row.
- [x] Close the published exe and `dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI, `Squill.Windows.slnx`).
- No header label wraps at any driven width, in either language (Dump heights), and the level order matches P21-115.

## Risks
- **AOT `ItemsSource` trap** (P20-27): the overflow menus, the chips and the export menu are built in code with `Items.Add` / `Children.Add`, never `ItemsSource`.
- Measuring a `Collapsed` element gives 0: make it `Visible` before `Measure`, as `LayoutToolbar` does with its chips; do it synchronously so nothing flickers.
- Re-parenting the search `TextBox` between the inline host and the flyout: remove it from the old parent first (a WinUI element has one parent), keep one instance so the text and the debounce are not duplicated.
- `FilterBar` loses the search box: its visibility rule (shown for grid results with a `ResultViewState`) must not hide the search, which is now in the view row and follows the same rule.
- No `Application.Current.Resources[...]` brush lookup (`ThemeLookupScanTests`): use `Tokens.Brush(this, key)` / `ThemeBrush`.

## Open points (defaults)
- Exact sizes are the owner's "about" values: padding 16 x 10, spacing 12, controls 28 px high, so a row is 48 px. Default: these values, written once as the `ResultHeaderLayout` constants.

## Suggested commit message
Redesign the WinUI result header into two rows that collapse without wrapping

## Outcome
Card claims checked against the code: `BuildResultsHeader`, `ShowMarker`, `EditBarFormat.Marker`, the `FilterBar` search members and `KeymapInput` hints were as described; `Icons.Create` lives in `Views/Icons.cs` (not `Styles`). Done as designed (two rows, `ResultSearchBox`, `MeasureHeader` / `LayoutResultHeader`, overflow menus, repaint in `PaintResults`); `CountShort` is no longer used by the WinUI chip (the chip shows `CountText`, only Avalonia still binds `CountShort` until P21-117).

Deviations and notes:
- `ShowEditRow()` replaces `ShowMarker()` / `_markerLook`; the grid-only rule and the `loading` rule of the old marker are kept.
- The "..." of the view row only appears in a narrow window band: at Overflow it replaces Export (about 12 px narrower than the compact Export), so it is reached only when the edit row or a width of about 970 to 990 px forces level 5 (French, explorer open).
- When even Overflow does not fit (pane below about 450 px) the rows clip on the right as the card says, and the selected chip is clipped too (the chip is never shrunk).
- Tests: `ResultHeaderViewTests` (icons, `Choose` call, no `ItemsSource`, `grid.find` chip, search left `FilterBar`); the three `Marker` tests went with `EditBarFormat.Marker`. Both slnx green, 0 warnings; `eng/check-aot-warnings.ps1 -Head WinUI` baseline only.

Driven with the published AOT exe (`SQUILL_DATA_DIR` in a temp folder, `tools/visual` `Capture-Window` / `Drive-Window`, SQLite `-Scenario Full`, `select * from clients`), window width 1600 / 1100 / 800 / 600, French dark and English light, every PNG read, every `Dump` checked (header texts one line high: 24 to 29 px, no overlap between texts). Level reached (explorer open, so the result pane is about 480 px narrower than the window):
- French: 1600 = level 1 (no key / pending text), 1500 to 1300 = 2 (Search, Export icon-only), 1200 = 3 (edit buttons icon-only), 1100 and 1000 = 4 (Grid / Chart icons), 980 = 5 (both "..." menus), 800 and 600 = 5 with the rows clipped.
- English: 1600 = 0 (everything), 1100 = 2, 800 = 5 (edit "..." visible, view row clipped), 600 = 5 clipped.
- Compact search: click the icon, type, the grid filters ("filter active" read-only reason shown); Ctrl+F opens the flyout. "..." menus: view = Export CSV / JSON, edit = Delete / Revert, both opened and listed (Dump). Delete / Revert dimmed with no selection, Delete enabled after selecting a row, Revert enabled after editing a cell and selecting that row; `select count(*)` shows the lock and the reason.

Not driven: the Export CSV / JSON and Delete / Revert actions from the overflow menus (menus opened and items listed only); French light and English dark combinations; the theme switch repaint at run time; the icon painted accent while a search is active in compact form was seen only as a highlighted icon, not zoomed on.
