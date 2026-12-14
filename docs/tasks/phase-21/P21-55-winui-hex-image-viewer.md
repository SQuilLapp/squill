# P21-55 - WinUI: hex and image viewer in the preview pane

Status: done
Depends on: P21-54

## Goal
Draw `BinaryPreviewViewModel` in the WinUI preview pane.

Exists today: `Views/CellPreviewPanel.cs`.

## Design decisions (final)
- `Hex | Image` toggle (Image only when detected); hex as a virtualized mono list; image with `BitmapImage.SetSourceAsync` over an in-memory stream, fit to the pane with a `1:1` button and the dimensions shown; a decode failure shows the message and falls back to hex.

## Out of scope
- Avalonia (P21-56).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3) with a SQLite table holding a PNG, a JPEG and random bytes (added to the verification scenario script).

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- None specific.

## Open points (defaults)
- None.

## Suggested commit message
Show the hex and image viewer in the WinUI preview pane

## Done notes
- New `Views/BinaryViewer.cs`: `Hex | Image` toggle (Image only for a detected, decodable picture), a `ListView` over one mono `TextBlock` per hex row (elements, not model objects: AOT trap), prev / next page buttons, `1:1` toggle (fit to the pane with `Stretch.Uniform`, or the pixels with scroll bars), `width x height px, N bytes`, `Save to file...` / `Load from file...`, error line. The image is decoded with `BitmapImage.SetSourceAsync` over an `InMemoryRandomAccessStream`; a failure shows `binary.imageFailed` and falls back to hex. `CellPreviewPanel` shows it for `IsBinary` and hides the text, tree toggle, Format and Apply. New strings `binary.viewHex`, `viewImage`, `actualSize`, `page`, `hexInfo`, `imageInfo`, `imageFailed` (en, fr).
- `tools/visual/New-VisualProfile.ps1 -Scenario Full` also builds `binary_samples.db` (table `media`: a generated 64x48 PNG, a JPEG and 300 seeded random bytes) with profile `binary-samples` (`scenario.sql` block).
- Verified: `Squill.Windows.slnx` Release `-warnaserror` 0 warnings, tests green (5347 passed, 368 skipped), `eng/check-aot-warnings.ps1 -Head WinUI` baseline only.
- Driven on the published exe (SQLite): the PNG and the JPEG open as Image (64 x 48 px), `1:1` switches to the real size, the random bytes open as Hex with the paging row; the pane layout fits at the default window width.
- Not driven: the `Hex` button on a picture, `Save to file` / `Load from file` dialogs, a corrupt picture (decode failure path), a multi-page dump.
