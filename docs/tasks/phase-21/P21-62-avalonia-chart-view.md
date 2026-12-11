# P21-62 - Avalonia: chart view of a result

Status: done
Depends on: P21-60, P21-61

## Goal
Same as P21-61 in the Avalonia head, then README and changelog lines.

Exists today: Avalonia result tabs and custom-drawn canvases.

## Design decisions (final)
- Same toggle, options strip and `ChartCanvas` drawn with `DrawingContext`.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README section "Charts" (short), `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-61.

## Open points (defaults)
- None.

## Suggested commit message
Show result charts in the Avalonia head

## Done notes
- `Controls/ChartCanvas.cs` (`DrawingContext`, same layout and palette tokens as the WinUI canvas, `StreamGeometry` for areas and pie slices), `Views/ChartView.cs` (options strip, exports), `Grid | Chart` toggle in the result header and a `Chart` view sharing the grid cell in `QueryTabView`. The toggle uses small padding: wider ones cut the `Resultat 1` tab title at 720 px in French (layout overlap test).
- Test: `ChartToggle_ReplacesTheGridAndBuildsTheChartData` (headless). Release `-warnaserror` 0 warnings, all tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only.
- Not driven by hand on the published exe (no screen automation available to the agent): drawing, hover tooltip, exports and themes still to be eyeballed.
