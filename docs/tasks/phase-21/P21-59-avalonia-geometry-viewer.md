# P21-59 - Avalonia: geometry viewer canvas

Status: done
Depends on: P21-57, P21-58

## Goal
Same as P21-58 in the Avalonia head, then the README and changelog lines.

Exists today: Avalonia custom-drawn canvases (`DataGridCanvas`, `ErDiagramCanvas`, `PlanGraphCanvas`).

## Design decisions (final)
- `GeometryCanvas` with `StreamGeometry`, same interactions and toggles as P21-58.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-58.

## Open points (defaults)
- None.

## Suggested commit message
Draw geometries on a canvas in the Avalonia head

## Done notes
- `Controls/GeometryCanvas.cs` (`StreamGeometry` per item built once per model, drawn under a transform; even-odd fill for holes; hit test with `FillContains` / `StrokeContains`), `Views/GeometryViewer.cs`, `Map` toggle in `CellPreviewPanel` (placed before the tree search box, which would otherwise push it out of the 340 px pane), `View as map` in `ColumnMenu` and a `MapHost` overlay in `QueryTabView`.
- Tests: `PreviewPane_GeoJsonValue_OffersTheMapAndDrawsTheShapes` and `ColumnMenu_ViewAsMap_ShowsTheOverlayAndCloseHidesIt` (headless). Release `-warnaserror` 0 warnings, tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only.
- Driven on the published Avalonia exe (SQLite `geo-samples`, dark / English): the small collection draws the polygon with its hole, the line, the points and a scale bar, a click on the line selects it and lists `Item route` / `name: Route`; the column menu `View as map` shows 4,504 items / 40,527 points. Not driven: PostgreSQL `jsonb`, light theme, French, wheel zoom and drag pan by hand.
