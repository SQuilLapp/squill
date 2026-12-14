# P21-52 - WinUI: the JSON tree in the preview pane

Status: done
Depends on: P21-51

## Goal
Show the JSON tree of P21-51 in the WinUI preview pane, with a `Text | Tree` switch.

Exists today: `Views/CellPreviewPanel.cs` (P20-40 ... P20-43: capped text, `Show all`, theme-following brushes).

## Design decisions (final)
- A segmented `Text | Tree` toggle in the pane header; the tree as a virtualized list of flattened visible rows (indent, chevron, key in mono, value preview coloured by kind with tokens), not a `TreeView` (virtualization and AOT safety); search box above it; context menu with the copy commands.
- Brushes through `Tokens.Brush` / theme repaint (P20-42 guard).

## Out of scope
- Avalonia (P21-53).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3): a 5 MB GeoJSON `jsonb` cell on PostgreSQL (or a TEXT cell on SQLite) - open, expand `features`, page, search `Polygon`, copy path; measure that the window stays responsive (the driver's response time).

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- Row height and scroll with paging rows: keep one row height.

## Open points (defaults)
- None.

## Suggested commit message
Show the JSON tree in the WinUI preview pane

## Done notes
- New `Views/JsonTreeList.cs`: a `ListView` over the flattened visible rows (each row is its own content: indent, chevron, key in mono, value coloured by kind with `SquillSyn*` / `SquillCellNull` tokens through `Tokens.Brush(this, ...)`, one 24 px row height, "Show N more" row), search box (250 ms debounce, Enter / Shift+Enter for next / previous hit, `n matches` / `1,000+ matches`), right-click menu (copy value, path, subtree as JSON to the clipboard), keyboard Right / Left / Enter. No `TreeView`. `CellPreviewPanel` gets the `Text | Tree` toggle (search box on the same row, so a short window keeps room for the list), hides Format / Apply and the truncation notice in tree mode, and shows `json.tooLarge` as the notice. New strings `json.viewText`, `json.viewTree`, `json.search`, `json.hits`, `json.hitsCapped`, `json.noHits`, `json.copyValue`, `json.copyPath`, `json.copySubtree` (en, fr).
- Verified: `Squill.slnx` and `Squill.Windows.slnx` Release `-warnaserror` 0 warnings; Windows solution tests green (5319 passed, 368 skipped, 0 failed); `eng/check-aot-warnings.ps1` baseline only.
- Driven on the published exe (SQLite TEXT cell, 5.07 MB FeatureCollection of 23,000 polygons): open the cell, tree shown by default; expand `features` (23000 children, 500 per page); page with the `Show 500 more` row (mouse); search `zone-22999` (found past 45 pages, path revealed and selected); search `Polygon` (`1,000+ matches`, cap); right-click `Copy path` put `$.features[0].geometry.type` on the clipboard. Dark / English and light / French both read. Responsiveness: typing a 7-character search on the 5 MB value and waiting for the hit count took 1.7 s in total through the driver (about 0.9 s of that is the driver's own start-up), the window answered UI Automation throughout.
- Not driven: `Copy value` and `Copy subtree as JSON` menu items (same code path as `Copy path`), the Enter key on the `Show more` row, a PostgreSQL `jsonb` cell.
