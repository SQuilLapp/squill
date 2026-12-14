# P21-46 - WinUI: the data compare view

Status: done
Depends on: P21-45

## Goal
Draw `DataCompareViewModel` in the WinUI head.

Exists today: `Views/SchemaCompareView.cs` (pickers, toolbar, script pane) as the layout pattern.

## Design decisions (final)
- Same top bar as the schema compare view (source, swap, target, `Compare`), a summary strip (identical / changed / only source / only target), a differences list with a kind filter, a detail pane showing source and target values side by side with changed cells highlighted, the script pane with `Run` and `Save .sql`.

## Out of scope
- Avalonia (P21-47).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3) on two SQLite files prepared by the verification scenario script.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- None specific.

## Open points (defaults)
- None.

## Suggested commit message
Show the data compare view in the WinUI head

## Done notes
- `Views/DataCompareView.cs` (code-built, no `ItemsSource`): source and target pickers with a table combo each, swap, `Compare` (becomes `Cancel` while comparing), `Columns` flyout (toggles of the compared columns, key columns locked), summary strip (identical text + three kind chips that filter the list, in a sideways scroller), difference list, detail grid (column / source / target, changed cells highlighted), script pane (`Generate script`, `Save .sql`, `Run on the target` in the danger colour on a production target, delete-rows option, editor read-only). Wired in `MainWindow` (area, tab, close, selection) and `TabInfo`. Tab opens from the palette action `Compare data`; the explorer menu `Compare data with...` is still not built (not in this card).
- Presentation additions needed by the view: `DataCompareViewModel.SwapCommand`, `ComparedColumns`, `KeyColumnCount`, public `Show` (test `Swap_exchanges_the_sides_...`). New catalog keys `datacompare.*` (EN and FR). `tools/visual/scenario.sql` now also gives `cmp_source` / `cmp_target` data differences on `clients` (1 changed, 1 only in the source, 1 only in the target).
- Driven (published exe, `dotnet publish -r win-x64`, SQLite `cmp-source` Staging -> `cmp-target` Production): palette `Compare data`, swap, table pick, compare (identical 11, changed 1, only source 1, only target 1), detail pane, kind filter chip, `Columns` flyout, `Generate script`, production confirmation dialog (3 statements), run (`3 statements executed`, new compare: identical 13). Dark + French and Light + English captured and read. AOT check: baseline warnings only.
- Defects found and fixed while driving: header overflowed a narrow tab (buttons unreachable; actions moved to their own row, chips scroll sideways), the lower pane squeezed the detail pane in a short window (rows now share the height).
- NOT driven: `Save .sql` (file dialog), cancelling a running compare, the key-less table message, WinUI Dark + English and Light + French, a window wider than 1440 px (the detail grid scrolls sideways when the properties panel is open), PostgreSQL.
