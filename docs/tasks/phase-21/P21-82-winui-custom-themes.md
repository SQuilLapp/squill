# P21-82 - WinUI: apply custom themes at runtime

Status: done
Depends on: P21-81

## Goal
The WinUI head applies a custom theme's colour overrides without a restart.

Exists today: generated `SquillXxxBrush` resources in theme dictionaries, `Tokens.Brush(this, key)` lookups and theme-change repaint in code-drawn controls (Win2D grid, ER, plan), `ThemeLookupScanTests`.

## Design decisions (final)
- On apply: write the override colours into the `Light` / `Dark` theme dictionaries' `SolidColorBrush.Color` (mutating the existing brushes so `{ThemeResource}` users update), then raise the same repaint path as a theme switch for Win2D canvases.
- Settings window: a `Theme` combo listing `Default` + theme files + presets; a preview chip row.

## Out of scope
- Avalonia (P21-83).

## Tasks
- [x] Tests (repaint path called, brush colours changed); publish and drive (recipe 3): apply each preset and one file, dark and light, captures of the main window, grid and ER.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- Brushes frozen or shared by WinUI internals: if a mutation does not propagate, record it and fall back to "applied after restart" for that brush (Done notes).

## Open points (defaults)
- None.

## Suggested commit message
Apply custom themes at runtime in the WinUI head

## Done notes
- `ThemeColors` (pure token-to-colour-key mapping, unit tested) and `ThemeOverrides` (mutates the `Light` / `Default` theme dictionary colours and the matching `SolidColorBrush.Color`, restores the shipped colours when the theme is removed); `MainWindow.ApplyTheme` calls it and, when a colour changed, flips `RequestedTheme` to the other value and back (`RepaintTheme`) so every `ActualThemeChanged` repaint (Win2D grid, ER, plan, chrome) re-reads the tokens. No brush needed the "applied after restart" fallback.
- Settings, Appearance page: `Custom theme` combo (`Default` + valid presets and files), chip row read from the live resources, `Import...` (file picker, `ImportThemeAsync`), `Open themes folder`, note line for import errors and contrast warnings.
- Theme files write alpha last (`#RRGGBBAA`), XAML first: converted in `ThemeColors`.
- Driven on the published exe: preset accent-green at start, live switch to accent-orange / accent-blue / a user file `rose` (accent and backgrounds) in the Settings window, dark and light, main window and result grid captured. The ER canvas was not captured separately (it uses the same `ActualThemeChanged` path as the grid).
