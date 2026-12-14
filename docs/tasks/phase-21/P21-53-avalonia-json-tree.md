# P21-53 - Avalonia: the JSON tree in the preview pane

Status: done
Depends on: P21-51, P21-52

## Goal
Same as P21-52 in the Avalonia head, then the README and changelog lines.

Exists today: the Avalonia preview pane (P20-40 ... P20-43).

## Design decisions (final)
- Same toggle, flattened virtualized list (`ListBox` with virtualization), search and menu.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README editing-data section line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-52.

## Open points (defaults)
- None.

## Suggested commit message
Show the JSON tree in the Avalonia preview pane

## Done notes
- New `Views/JsonTreeList.cs` (a `ListBox` over the flattened visible rows: indent, chevron, mono key, value coloured by kind with the `SquillSyn*` / `SquillCellNull` tokens, 24 px rows, "Show N more" row that appends its page without moving the scroll position, search with 250 ms debounce, Enter / Shift+Enter for next / previous match, right-click copy value / path / subtree, Right / Left / Enter keys on a tunnel handler) and the `Text | Tree` toggle in `CellPreviewPanel` (search box on the toggle row; tree mode hides Format, Apply and the truncation notice; `json.tooLarge` shown as the notice). Chevron and "show more" clicks act on release so the press still selects the row and focuses the list. No new strings (the `json.*` keys of P21-52). README and CHANGELOG lines for the whole JSON tree feature added.
- Tests: two headless tests in `CellPreviewPanelUiTests` (toggle shows and hides tree, search box, Format; keys expand / collapse and Enter pages the "show more" row of a 600-item array). `Squill.slnx` Release `-warnaserror` 0 warnings, all tests green (5183 passed, 418 skipped), `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only.
- Driven on the published Avalonia exe (SQLite TEXT cell, 3.5 MB FeatureCollection of 23,000 polygons, dark / English): tree shown by default; expand `features` with the chevron (23000 children, first 500); End then Enter on the `Show 500 more` row (page appended, scroll kept); search `zone-22999` (2 matches, path revealed and selected); search `Polygon` (`1,000+ matches`, cap message); right-click `Copy path` put `$.features[0].geometry.type` on the clipboard; `Text` toggle shows the text, Format / Show all and the truncation notice again, search box hidden.
- Not driven: `Copy value` and `Copy subtree as JSON` items, the `json.tooLarge` notice (needs a value above 50 MB), the light theme, a PostgreSQL `jsonb` cell. Note: `eng/check-aot-warnings.ps1` publishes to a temp folder, so the exe to drive must be published separately (`dotnet publish src/Squill.App.Avalonia -c Release -r win-x64`).
