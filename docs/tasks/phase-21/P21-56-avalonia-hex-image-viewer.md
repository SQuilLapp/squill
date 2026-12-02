# P21-56 - Avalonia: hex and image viewer in the preview pane

Status: done
Depends on: P21-54, P21-55

## Goal
Same as P21-55 in the Avalonia head, then README and changelog lines.

Exists today: the Avalonia preview pane.

## Design decisions (final)
- Same toggle; image with `Avalonia.Media.Imaging.Bitmap` from a stream (WebP may not decode: fall back to hex and say so).

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-55.

## Open points (defaults)
- None.

## Suggested commit message
Show the hex and image viewer in the Avalonia preview pane

## Done notes
- New `Views/BinaryViewer.cs` (Avalonia twin of the WinUI one): `Hex | Image` toggle (Image only for a detected, decodable picture), a virtualized `ListBox` of mono hex rows, prev / next page buttons, `1:1` toggle (`Stretch.Uniform` or `Stretch.None` with scroll bars), `width x height px, N bytes`, `Save to file...` / `Load from file...`, error line. The picture is decoded with `Avalonia.Media.Imaging.Bitmap` from a `MemoryStream`; a decode failure (WebP may not decode) shows `binary.imageFailed` and falls back to hex. `CellPreviewPanel` shows it for `IsBinary` and hides the text, tree toggle, Format and Apply. No new strings (the `binary.*` keys of P21-55). README and CHANGELOG lines for the whole binary viewer feature.
- Tests: one headless test in `CellPreviewPanelUiTests` (a 5-byte BLOB opens the hex list, a 1x1 PNG shows the image or the hex fallback with the notice). `Squill.slnx` Release `-warnaserror` 0 warnings, tests green (5208 passed, 418 skipped), `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only.
- Driven on the published Avalonia exe (SQLite `binary-samples`, dark / English): the PNG opens as Image (64 x 48 px, 7,575 bytes), `1:1` shows the real size, `Hex` shows the dump with the paging row and `Save to file...`.
- Not driven: the JPEG and random rows, the light theme and French, `Save to file` / `Load from file` dialogs, a corrupt picture on the real exe, a multi-page dump. The hex line is wider than the default pane (the ASCII column is clipped without a horizontal scroll bar).
