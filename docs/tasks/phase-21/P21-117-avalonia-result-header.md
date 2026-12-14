# P21-117 - Avalonia: two-row result header that collapses without wrapping

Status: done
Depends on: P21-115, P21-116

## Goal
Same redesign as P21-116 in the Avalonia head, then the README and changelog lines and the removal of the catalog keys the old header used. Last card of the result header redesign (P21-115 -> P21-116 -> P21-117).

Exists today: `src/Squill.App.Avalonia/Views/QueryTabView.axaml`, `ResultsPanel` row 0 = one 32 px `Border` (padding `8,0`) with a `DockPanel`: right `StackPanel` (spacing 4) holding `ViewToggle` (`GridToggle` / `ChartToggle` text `ToggleButton`s), `RowTools` (icon-only 26 px `AddRow` / `DeleteRows` / `RevertRows`, `Click="OnAddRow"` ...) and `ExportButton` (`Flyout` with `ExportMenu`, `ExportTitle`, `ExportCsv`, `ExportJson`); left `ResultTabs` (`ListBox` `Classes="pills"`, `ItemsSource="{Binding Results}"`, template = `Title` + `CountText`); middle `Marker` (`MarkerIcon`, `MarkerText`, `TextTrimming`). Row 1 `v:FilterBar` (`Views/FilterBar.axaml(.cs)`: `AddFilter`, chips, `Search` `TextBox` width 220 with the `ShortcutText` chip from `KeymapInput.Show(ShortcutText, "grid.find")`, `ClearSearch`, debounce in `OnSearchTextChanged`, `FocusSearch`). Row 2 `EditBar` (commit bar). Code-behind `QueryTabView.axaml.cs`: `ShowChartMode`, `ShowEditBar` (marker text from `results.editable` / `results.readOnly`), `RefreshEditBar`, `OnAddRow` / `OnDeleteRows` / `OnRevertRows`, `keys.Add("grid.find", FilterBar.FocusSearch)`, `KeymapInput.Follow(this, ShowShortcuts)`, `LayoutToolbar()` (editor toolbar degrade loop). Icons in `Styles/Icons.axaml` (`StreamGeometry`).

## Design decisions (final)
- Same structure, texts, colours, sizes, levels, overflow contents, dimming, tooltips and filtered read-only rule as P21-116 (read its Design decisions; the values are not repeated here). Row 0 of `ResultsPanel` becomes a `StackPanel` with the view row `Border` and the edit row `Border`.
- **XAML where it is static, code where it changes**: the two rows are declared in `QueryTabView.axaml` (named elements, `{loc:Text ...}` for fixed labels, `TextWrapping="NoWrap"` on every header `TextBlock`); level switching, measuring and the dynamic texts (`ResultHeaderText.*`, `CountText`) are in code-behind. `ResultTabs` keeps its `ItemsSource` binding (the AOT `ItemsSource` trap is WinUI only) and is wrapped in a horizontal `ScrollViewer` whose `MaxWidth` the layout pass sets.
- **Search moves to the view row** as a new `Views/ResultSearchBox.axaml(.cs)` `UserControl` carrying the `Search` box, icon, `ShortcutText` chip, `ClearSearch`, the debounce and the blocked state from `FilterBar` (behaviour unchanged). Compact form: an icon `Button` with a `Flyout` that hosts the same `TextBox` instance (re-parented, one instance). `FilterBar` keeps `AddFilter` and the chips, with `Height` 44, padding `16,0`, `AddFilter` padding `12,0`.
- **Overflow menus**: `MenuFlyout`s with `MenuItem`s created in code (view row: Export CSV, Export JSON; edit row: Delete, Revert).
- **Measuring**: `MeasureHeader()` sets each group to the form to measure, `IsVisible = true`, `Measure(new Size(double.PositiveInfinity, rowHeight))`, reads `DesiredSize.Width`, `Math.Ceiling`, restores; the cached `ResultHeaderWidths` is dropped on the same events as P21-116 (selected result, `CountText`, `Results`, editor, key columns, pending count, reason, `KeymapInput.Follow` refresh). `LayoutResultHeader()` runs on the view row's `SizeChanged` and after each cache drop and applies `ResultHeaderLayout.Choose(viewRow.Bounds.Width, widths)`.
- **Icons**: `SquillIconUnlock`, `SquillIconChart`, `SquillIconDownload`, `SquillIconMore` added to `Styles/Icons.axaml` with the path data of P21-116 (`StreamGeometry`).
- **Catalog clean-up**: once both heads are switched, delete `results.editable` and `results.readOnly` from both catalogs if a grep of `src/` finds no use left (the `query.readOnly.<code>` reasons and `results.readOnly.filtered` stay).

## Out of scope
- WinUI, the commit bar, new keymap actions, filter or chart features, the editor toolbar.

## Tasks
- [x] Headless tests first, `tests/Squill.App.Avalonia.Tests/ResultHeaderUiTests.cs` (style of `LayoutOverlapTests`): a query tab with an editable SQLite result and one with a read-only result, laid out at widths 1600, 1100, 800, 600 and 400, in French and in English: every header `TextBlock` is one line high (`Bounds.Height` equals its height at 1600), no two header elements overlap, the level reached is the one `ResultHeaderLayout.Choose` returns for the measured widths, French reaches each level at a larger width than English; Delete / Revert disabled without selection and enabled after selecting a modified row; the overflow menus hold the moved items at `Overflow`.
- [x] Update `EditBarUiTests`, `FilterBarUiTests` and `GridEditingUiTests` for the moved elements (search box now in `ResultSearchBox`, `RowTools` / `MarkerText` replaced); `KeymapKeyTests` and `LayoutOverlapTests` stay green.
- [x] Implement.
- [x] AOT publish (`eng/check-aot-warnings.ps1 -Head Avalonia`, baseline only), start the published exe, drive it as in P21-116: widths 1600, 1100, 800 and 600 (`Capture-Window.ps1 -Width/-Height`), French dark and English light, read every PNG, `Drive-Window.ps1 -Action Dump` heights for the no-wrap check; the flyouts (compact search, "..." menus) are invisible to the capture tools (P20-19): check them through the headless tests and write `not driven (popup)` in the Done notes.
- [x] README: in the grid editing paragraph, one line on the header (labelled Add row / Delete / Revert, pending count, read-only reason; the header folds labels to icons on a narrow window). `CHANGELOG.md` under `[Unreleased]`, `### Changed`: "Result header, in both heads: two rows (view, then edit) with labelled edit buttons, the row count and the pending changes; on a narrow window labels fold to icons in a fixed order and never wrap."
- [x] Catalog clean-up (above); parity, used-keys and string scanner green.
- [x] Close the published exe and `dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).
- No header label wraps at any tested or driven width, in either language.

## Risks
- Avalonia measures an invisible control as 0, like WinUI: set `IsVisible = true` before `Measure`.
- A headless window ignores a new `Width` once shown (see the comment in `LayoutOverlapTests.Check`): lay the content out at the size under test the same way.
- Re-parenting the search `TextBox` (Avalonia `Panel.Children.Remove` then `Add`, or `Flyout.Content`): one logical parent at a time, or Avalonia throws.
- `TextBlock` in a `DockPanel` with the last child filling can shrink and trim: header groups sit in a `Grid` with `Auto` columns so they keep their desired width.

## Open points (defaults)
- None beyond P21-115 / P21-116.

## Suggested commit message
Redesign the Avalonia result header into two rows that collapse without wrapping

## Outcome
Card claims checked against the code: row 0 of `ResultsPanel`, `FilterBar`, `ShowEditBar`, `RefreshEditBar` and `LayoutToolbar` were as described. Done as designed: `ResultsPanel` row 0 is a `StackPanel` with `ViewRow` and `EditRow` (XAML), `Views/ResultSearchBox.axaml(.cs)`, `MeasureHeader` / `LayoutResultHeader` / `InvalidateHeader` in the code-behind, overflow `MenuFlyout`s built in code, four icons, `FilterBar` without the search (height 44, padding `16,0`, `AddFilter` padding `12,0`). `ResultViewModel.CountShort` is removed (the chip binds `CountText`); `results.editable` and `results.readOnly` are removed from both catalogs (no use left).

Deviations and notes:
- Search `TextBox` keeps its `InnerLeftContent` / `InnerRightContent` (icon, `grid.find` chip, clear button). After a round trip through the compact flyout the published app showed it without the icon and the chip (headless does not reproduce it), so `ResultSearchBox.RefreshAdornments()` sets both contents again after each move. A first try with the adornments overlaid in a `Grid` was dropped: `TextOverlap` flags a chip drawn over its own box.
- The view and edit rows have `ClipToBounds` so an overflowing row clips instead of drawing past the pane. Edit-row spacing around `PendingText` is not doubled (the flexible space already counts one `ItemSpacing`).
- Improvement over WinUI: in Avalonia the view row's "..." is reachable at 800 and 600 px with the explorer open (the rows only clip below about 400 px of pane); I did not touch `ResultHeaderLayout`.
- Tests: new `ResultHeaderUiTests` (editable and read-only result at 1600, 1300, 1100, 1000, 900, 800, 700, 600 and 500 and 400 px in both languages: every header `TextBlock` as high as at 1600, no overlap from 600 px up, the row as wide as the view, the chosen level fits, folding never unfolds on a narrower view, French folds earlier than English at some width, Delete / Revert follow the selection, the overflow menus hold Export CSV / JSON and Delete / Revert, the compact search flyout hosts the same box and gives it back); `EditBarUiTests` and `FilterBarUiTests` updated for the moved elements. The "level equals `Choose`" check is indirect (fits, monotonic, French earlier): the measured widths are private. Note: `Headless.Session.Dispatch(Func<Task>)` (used directly by older test classes) returns at the first await off the UI thread; the new tests use `Headless.Dispatch`.
- `Squill.slnx` 5561 passed / 0 failed, `Squill.Windows.slnx` 5721 passed / 0 failed, 0 warnings; `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only.

Driven with the published AOT exe (`dotnet publish -r win-x64` into a temp folder after the last code change, `SQUILL_DATA_DIR` in a temp folder, `tools/visual` `Capture-Window` / `Drive-Window`, SQLite `-Scenario Full`, `select * from clients`), window width 1600 / 1100 / 800 / 600, French dark and English light, every PNG read, every `Dump` checked (header texts one line high and unchanged across widths, no overlap). Levels reached (explorer open):
- French: 1600 = 0 (key and pending text shown), 1100 = 1 (no key / pending text, labels still shown), 800 and 600 = 5 (both "..." menus, compact search, icon-only toggle).
- English: 1600 = 0, 1100 = 0, 800 = 2 (Search and Export icon-only, edit labels shown), 600 = 5.
- Read-only `select count(*) from clients` (French, 1600): lock, "Lecture seule" and the reason, no buttons. Delete enabled after clicking a cell, Revert dimmed (English, 1600).
- Popups are invisible to the capture tools (P20-19), so they were read from the UI Automation dump: view "..." lists `Export CSV` / `Export JSON`, edit "..." lists `Delete` / `Revert`; compact search: click the icon, type, the grid filters (state turns `Read-only`, `ClearSearch` present), `Esc` clears and closes, the box is back inline with its icon and chip at 1600.

Not driven: the Export CSV / JSON and Delete / Revert actions from the overflow menus (menus opened and items listed only), `Ctrl+F` opening the compact flyout (covered by the headless test through `FocusSearch`), French light and English dark combinations, a theme switch at run time, the accent colour of the compact search icon while a search is active (seen only through the dump), the 400 px width (headless only).
