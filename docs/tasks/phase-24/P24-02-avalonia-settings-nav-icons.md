# P24-02 - Avalonia: a distinct icon for each Settings section

Status: done
Depends on: P24-01

## Goal
The Avalonia twin of P24-01: the Keymap, AI assistant and Advanced entries of the Settings navigation stop sharing the "sun" (`SquillIconSettings`) and get the same keyboard, sparkle and sliders icons as WinUI.

Exists today (checked in the code at `97eeb7a`):
- `src/Squill.App.Avalonia/Views/SettingsWindow.axaml` lines 98-113: each navigation entry is a `StackPanel` with `<Path Classes="icon" Width="18" Height="18" Data="{StaticResource SquillIcon...}" />` and its text:

| Entry (line, text key) | Current icon | Target icon |
|---|---|---|
| 98, `settings.appearance` | `SquillIconView` | unchanged |
| 101, `settings.editor` | `SquillIconSnippets` | unchanged |
| 104, `settings.grid` | `SquillIconTable` | unchanged |
| 107, `settings.keymap` | `SquillIconSettings` (sun) | **`SquillIconKeyboard`** |
| 110, `settings.assistant` | `SquillIconSettings` (sun) | **`SquillIconSparkle`** (added by P23-04 or here) |
| 113, `settings.advanced` | `SquillIconSettings` (sun) | **`SquillIconSliders`** |

- Icons are `StreamGeometry` resources in `src/Squill.App.Avalonia/Styles/Icons.axaml`, same 24 x 24 grid and path syntax as WinUI. `SquillIconSettings` stays on the main window's settings button (`MainWindow.axaml`).

## Design decisions (final)
- Add `SquillIconKeyboard`, `SquillIconSliders` and (if P23-04 has not) `SquillIconSparkle` to `Styles/Icons.axaml` as `StreamGeometry` with the **exact path data of P24-01** (copy it from `src/Squill.App.WinUI/Styles/Icons.xaml`). Plain geometry resources: no dependency, AOT-safe.
- Change the three `Data=` attributes of lines 107, 110 and 113. Nothing else changes.

## Out of scope
- WinUI (P24-01). Redrawing `SquillIconSettings` (phase open question 9). Any other icon or page.

## Tasks
- [x] Test first in `tests/Squill.App.Avalonia.Tests` (headless, like `PanelsUiTests`): open `SettingsWindow`, collect the `Path.Data` of the six navigation entries, assert six distinct geometries and that the Keymap, Assistant and Advanced entries use the resources `SquillIconKeyboard`, `SquillIconSparkle`, `SquillIconSliders` (compare with `Application.Current.FindResource(...)`). See it fail.
- [x] Add the geometries, change the three lines. Check by grep that the three path strings are identical in `Icons.xaml` (WinUI) and `Icons.axaml` (Avalonia).
- [x] `CHANGELOG.md`, under `## [Unreleased]`: replace `_Nothing yet._` if it is still there (else add to the existing `### Changed` list) with `### Changed` and the line `- Settings: the Keymap, AI assistant and Advanced sections have their own icons (keyboard, sparkle, sliders) instead of the same sun icon.`
- [x] Drive (recipe 3 of [phase 21](../phase-21/recipe.md)): `rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia` (baseline only), start `artifacts/aot-check/avalonia/Squill.App.Avalonia.exe` with a scratch `SQUILL_DATA_DIR`, open Settings with `tools/visual/Drive-Window.ps1`, capture the Settings window with `tools/visual/Capture-Window.ps1` (Avalonia's Settings is a real window), dark French and light English; read each PNG zoomed on the navigation column and compare with the WinUI captures of P24-01 (same three icons). Captures are not committed.
- [x] Recipe 2 acceptance (Avalonia): close the app, `dotnet build-server shutdown`, remove the scratch folder.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green, AOT check baseline only, PNGs read (or `not driven (<why>)`), changelog line present.

## Risks
- A duplicate `SquillIconSparkle` key if P23-04 ran first: reuse it.

## Suggested commit message
Give the Avalonia Settings sections a distinct icon each and note it in the changelog

## Done notes
- `SquillIconSparkle` already existed in Avalonia (P23-04): reused. Added `SquillIconKeyboard` and `SquillIconSliders` (path strings identical to WinUI, checked by grep); Keymap, Assistant and Advanced entries changed. `SettingsNavIconsTests` written first (failed), then green. CHANGELOG line added to the existing `### Changed` list.
- Build `-warnaserror` 0 warnings on `Squill.slnx` and `Squill.Windows.slnx`; both test suites green (0 failures). `eng/check-aot-warnings.ps1 -Head Avalonia`: baseline only.
- Driven on a published exe (own `-o` folder, scratch `SQUILL_DATA_DIR`): Settings window captured by a screen copy of its rectangle, dark/French and light/English; both PNGs read: six distinct icons (eye, `< >`, table, keyboard, sparkle, sliders). Not driven: a capture of the main window's settings button (main window files untouched, still `SquillIconSettings`).
