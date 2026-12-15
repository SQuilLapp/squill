# P24-01 - WinUI: a distinct icon for each Settings section

Status: done
Depends on: none

## Goal
In the WinUI Settings window, three sections of the left navigation show the same "sun" icon (`SquillIconSettings`: a circle with eight rays). Give every section its own meaningful icon, from SQuilL's own line-icon set, the same as the Avalonia head (P24-02).

Exists today (checked in the code at `97eeb7a`):
- `src/Squill.App.WinUI/Views/SettingsWindow.xaml.cs` lines 142-147 build the six navigation entries with `Nav(item, iconKey, textKey)`:

| Entry (`x:Name`, text key) | Current icon | Target icon |
|---|---|---|
| `NavAppearance`, `settings.appearance` | `SquillIconView` (eye) | unchanged |
| `NavEditor`, `settings.editor` | `SquillIconSnippets` (`< >`) | unchanged |
| `NavGrid`, `settings.grid` | `SquillIconTable` | unchanged |
| `NavKeymap`, `settings.keymap` | `SquillIconSettings` (sun) | **`SquillIconKeyboard`** (new) |
| `NavAssistant`, `settings.assistant` | `SquillIconSettings` (sun) | **`SquillIconSparkle`** (new here, or from P23-02 if already done) |
| `NavAdvanced`, `settings.advanced` | `SquillIconSettings` (sun) | **`SquillIconSliders`** (new) |

- Icons are path strings in `src/Squill.App.WinUI/Styles/Icons.xaml` (`x:String`, 24 x 24 grid), drawn by `Views/Icons.cs` as stroked paths (1.5, round caps and joins). No icon font, no package.
- `SquillIconSettings` is also the main window's settings button (`MainWindow.Chrome.cs`); that use does not change.

## Design decisions (final)
- Three new path strings in `Styles/Icons.xaml`, drawn for SQuilL on the 24 x 24 grid, same stroke rules as the others (no new dependency, no font, plain resource strings: AOT-safe, no reflection):
  - `SquillIconKeyboard`: `M3,6 H21 V18 H3 Z M6.5,9.5 H7.5 M10,9.5 H11 M13,9.5 H14 M16.5,9.5 H17.5 M6.5,12.5 H7.5 M10,12.5 H11 M13,12.5 H14 M16.5,12.5 H17.5 M8,15.5 H16` (a keyboard: frame, two rows of keys, space bar).
  - `SquillIconSparkle`: the exact path of P23-02 (`M12,3 L13.6,10.4 L21,12 L13.6,13.6 L12,21 L10.4,13.6 L3,12 L10.4,10.4 Z M19,2.5 V6.5 M17,4.5 H21`). If P23-02 already added it, reuse it; if not, add it here with that exact path, and P23-02 then finds it present (its test only checks that it exists). Same icon as the assistant's toolbar button, so the section and the feature match.
  - `SquillIconSliders`: `M4,6 H20 M4,12 H20 M4,18 H20 M8,4 V8 M16,10 V14 M11,16 V20` (three sliders with their knobs: "advanced tuning").
- Lines 145-147 change to the three new keys; nothing else in the window changes (no layout, no text).
- The same three path strings go into the Avalonia head by P24-02 (identical data, so both heads look the same).

## Out of scope
- Avalonia (P24-02). Redrawing `SquillIconSettings` itself (it stays the main window's settings button; phase open question 9). Any other icon, any change to the pages.

## Tasks
- [x] Test first, `tests/Squill.App.WinUI.Tests/SettingsNavIconsTests.cs` (source scan like `AutoRefreshButtonTests.Timer_icon_exists`): the six `Nav(` calls of `SettingsWindow.xaml.cs` use six distinct icon keys; Keymap uses `SquillIconKeyboard`, Assistant `SquillIconSparkle`, Advanced `SquillIconSliders`; each of the three keys exists in `Styles/Icons.xaml`. See it fail.
- [x] Add the three paths (or two, if `SquillIconSparkle` exists), change the three `Nav(...)` lines.
- [x] Drive (recipe 3 of [phase 21](../phase-21/recipe.md)): `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI` (baseline warnings only), start `artifacts/aot-check/winui/Squill.App.WinUI.exe` with a scratch `SQUILL_DATA_DIR` (see `tools/visual/README.md`), open Settings (`tools/visual/Drive-Window.ps1 -Action Click -Process Squill.App.WinUI -Name <settings button name from a Dump>`), capture the Settings window with `tools/visual/Capture-Window.ps1` (if it picks the main window, bring the Settings window to the front and use `-Method Screen`; if neither works, write `not driven (<why>)`). Dark theme French (`SQUILL_LANGUAGE=fr`) and light theme English. Read each PNG zoomed on the navigation column: six different icons, keyboard, sparkle and sliders readable at 18 px, the checked entry's accent bar unchanged. Captures are not committed.
- [x] Recipe 2 acceptance (WinUI): close the app, `dotnet build-server shutdown`, remove the scratch folder.

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.Windows.slnx -c Release` green, AOT check baseline only, the PNGs read (or `not driven (<why>)` in the Done notes).

## Risks
- `SquillIconSparkle` added by two cards: whichever runs second must reuse it, not add a duplicate key (a duplicate `x:Key` fails the XAML compile, so the build catches it).

## Suggested commit message
Give the WinUI Settings sections a distinct icon each (keyboard, sparkle, sliders)

## Done notes
- `SquillIconSparkle` already existed (P23-02): reused. Added `SquillIconKeyboard` and `SquillIconSliders` with the card's paths; Keymap, Assistant and Advanced entries changed. `SettingsNavIconsTests` written first (failed: 4 distinct icons), then green. The main window rail keeps `SquillIconSettings`.
- Build `-warnaserror` 0 warnings on `Squill.slnx` and `Squill.Windows.slnx`; both test suites green (0 failures). `eng/check-aot-warnings.ps1 -Head WinUI`: baseline only.
- Driven on a published exe (own `-o` folder, because the script's output is not kept): Settings window captured by a screen copy of its rectangle (`Capture-Window.ps1` targets the main window), dark/French and light/English; both PNGs read: six distinct icons (eye, `< >`, table, keyboard, sparkle, sliders), accent bar on the checked entry unchanged. Not driven: a capture of the main window's settings button (code untouched, `MainWindowTitle` rail still uses `SquillIconSettings`).
- Hand-over P24-02: the Avalonia head needs the same two new path strings (sparkle may already exist there).
