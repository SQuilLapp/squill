# P21-83 - Avalonia: apply custom themes at runtime

Status: done
Depends on: P21-81, P21-82

## Goal
Same as P21-82 in the Avalonia head (replace the brushes in the theme dictionaries; `DynamicResource` users update), then README and changelog lines.

Exists today: generated AXAML token dictionaries, `DynamicResource` brushes, custom-drawn canvases.

## Design decisions (final)
- Same settings UI; canvases invalidate on the theme-changed event.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README "Language and screens" line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-82.

## Open points (defaults)
- None.

## Suggested commit message
Apply custom themes at runtime in the Avalonia head

## Done notes
- `Services/ThemeOverrides` mutates the shared `SolidColorBrush` colours of the Dark / Light token dictionaries (so `DynamicResource` users update) and restores the shipped colours when the theme is removed; `App.ApplyTheme` then flips `RequestedThemeVariant` to the other value and back so the canvases (`ActualThemeVariantChanged`) repaint.
- Settings, Appearance page: `Custom theme` combo, colour chips, `Import...`, `Open themes folder`, note line (same keys as WinUI).
- Tests: `ThemeOverridesTests` (headless: key mapping, live brush changed and restored).
- Driven on the published exe: preset accent-green at start, live switch to accent-orange and to Light in Settings. The result grid and ER canvas were not captured separately (same variant-flip path).
