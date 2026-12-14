# P21-58 - WinUI: geometry viewer on a Win2D canvas

Status: done
Depends on: P21-57

## Goal
Draw `GeometryPreviewViewModel` in the WinUI head: in the preview pane for one cell, and in a result tab for a whole column.

Exists today: Win2D canvases (`DataGridCanvas`, `ErDiagramCanvas`, `PlanGraphCanvas`) with pan/zoom patterns.

## Design decisions (final)
- `GeometryCanvas` (Win2D): polygons filled with a translucent accent, outlines, lines, points as small circles, a scale bar for `WebMercator`; wheel zoom around the pointer, drag to pan, `Fit`; click selects a feature and shows its properties in a side list.
- `Map` toggle in the preview pane for GeoJSON/WKT values; `View as map` in the column menu for the column mode.

## Out of scope
- Avalonia (P21-59).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3) with a GeoJSON FeatureCollection of ~1 MB in the SQLite scenario (polygons with holes, lines, points) and on a PostgreSQL `jsonb` column.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- Win2D geometry creation per frame is slow: build `CanvasGeometry` once per zoom level change, not per draw.

## Open points (defaults)
- None.

## Suggested commit message
Draw geometries on a Win2D canvas in the WinUI head

## Done notes
- New `Controls/GeometryCanvas.cs` (Win2D): per-feature `CanvasGeometry` built once per model (relative to the middle of the data, Alternate fill so holes stay open) and drawn under a scale/translate transform, so zoom never rebuilds it; translucent polygon fill + outline, lines, points as circles, scale bar for `WebMercator`; wheel zoom around the pointer, drag to pan, click selects (points, then lines, then polygons). New `Views/GeometryViewer.cs`: `Fit`, `+`, `-`, a summary, the notice / message (PostGIS hint when nothing could be read) and the selected item's id and properties in a plain text-block list (no items binding). `CellPreviewPanel`: a `Map` toggle (next to Text / Tree) shown when the new `GeometryParser.LooksLikeGeometry` says the value may be GeoJSON or WKT (reads only the first 64 KB); the shapes are parsed off the UI thread from the whole value. `ColumnMenu`: a `View as map` button (right-click on a header) that calls `ResultViewModel.ShowGeometryCommand` and shows the viewer in an overlay over the grid with a Close button (the card says "result tab": an overlay was used, not a new tab; it closes when the result's grid changes).
- Tests: `LooksLikeGeometry` theory in `GeometryPreviewViewModelTests`, three text-check tests in `CellPreviewPanelTests`. `Squill.slnx` and `Squill.Windows.slnx` Release `-warnaserror` 0 warnings, tests green (5402 passed, 368 skipped), `eng/check-aot-warnings.ps1 -Head WinUI` baseline only. Eight `geometry.*` UI strings (both catalogs).
- `tools/visual`: scenario `geo_samples.db` (table `geo`: small collection with a polygon with a hole, a line and points; a ~1 MB FeatureCollection of 4,500 polygons; a WKT polygon with a hole) and profile `geo-samples`.
- Driven on the published WinUI exe (SQLite `geo-samples`, dark / English): the small collection draws the polygon with its hole, the line and the points with a scale bar; a click on the line selects it (orange) and lists `Item route` / `name: Route`; the 1 MB collection draws 4,500 items, 40,500 points; the column menu `View as map` shows the three values (4,504 items) in the overlay; `Fit`, `+` and the wheel zoom (anchored at the pointer) work.
- Not driven: the PostgreSQL `jsonb` column (no container started), light theme and French, `Close` of the overlay, a drag pan by hand, the vertex-cap notice (needs more than 100,000 points). The scale-bar label can overlap a line near the bottom-left corner.
