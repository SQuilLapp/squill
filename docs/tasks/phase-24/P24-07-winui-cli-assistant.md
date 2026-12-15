# P24-07 - WinUI: choose an AI CLI in Settings and use it from the assistant panel

Status: todo
Depends on: P24-06, P23-03

## Goal
Draw the CLI provider in the WinUI head: the AI settings page swaps the base URL and key rows for the command rows when a CLI preset is chosen, the third-party notice and the tools warning are always visible there, the preview dialog shows the command section and the CLI note, and the panel shows the CLI errors. Drive it on the published exe with fake CLI scripts (never a real CLI).

Exists today (after P23-02, P23-03, P24-05, P24-06):
- `src/Squill.App.WinUI/Views/SettingsWindow.xaml(.cs)`, `PageAssistant`: status row with `Turn on` / `Turn off` and `ErrorText`, provider `ComboBox` of `Presets` (items added in code), base URL, model, key row (hidden for a local URL), privacy rows, `Test`; consent `ContentDialog` on the Settings window's `XamlRoot`.
- `Views/AssistantPreviewDialog.cs`: built from `AssistantPreviewViewModel` (warning, header, one `Expander` per section, summary, note).
- The assistant panel draws error system entries already (P23-02).

## Design decisions (final)
- **Settings page, CLI rows** (same `RowTitleStyle` / `RowDescStyle` grid rows as the page): shown only while `IsCli`, in place of the base URL and key rows:
  1. `assistant.cli.command`: a `TextBox` with `CliCommand` (stored on `LostFocus`, as the base URL is today) and a `Detect` button (`assistant.cli.detect`, `GhostButtonStyle`) calling `DetectCommand()`; `CommandStatusText` under it (12 px `SquillFg2Brush`).
  2. `assistant.cli.arguments`: a `TextBox` with `CliArguments`, mono font, stored on `LostFocus`; description `assistant.cli.argumentsDesc`.
  3. `assistant.cli.timeout`: a `NumberBox` 10 ... 600 (inline spin, as `AssistantMaxTables`).
  4. The notice: `SquillIconWarning` (16 px) + `ThirdPartyText` (wrapped, `SquillFgBrush`), and `ToolsWarningText` under it in `SquillDangerBrush` when not empty. Always visible while a CLI is chosen, also while the assistant is off.
  The model row stays (all presets use `{model}`). The `ErrorText` of the status row shows `assistant.cli.turnedOff` after a command change (P24-05).
- **Preview dialog**: `CliNoteText`, when not empty, right under the header line (12 px `SquillFg2Brush`); the command section is a normal expander (first, expanded). No other change; `Send` still never default, `Enter` still cancels.
- **Panel**: nothing new to draw (errors are system entries); check by the drive that a long `CommandFailed` text wraps and does not widen the panel.
- WinUI AOT rules: no `ItemsSource`, no `Application.Current.Resources[...]` brush lookup, rows built or toggled in code.

## Out of scope
- Avalonia (P24-08), README / changelog / ADR (P24-08). A file picker for the command (phase open question 7). Anything listed out of scope in P24-04 ... P24-06.

## Tasks
- [ ] Tests first (source scan, `tests/Squill.App.WinUI.Tests/AssistantDialogsTests.cs` and the settings tests of P23-03): `SettingsWindow` reads `IsCli`, `CommandStatusText`, `ThirdPartyText`, `ToolsWarningText`, calls `DetectCommand`, writes `CliCommand`, `CliArguments`, `CliTimeoutSeconds` through `UpdateAsync`; the preview dialog reads `CliNoteText`; no `ItemsSource`, no `Brush"]`. See them fail.
- [ ] Implement.
- [ ] Drive (recipe 3 of [phase 21](../phase-21/recipe.md)) on `artifacts/aot-check/winui/Squill.App.WinUI.exe` (from `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI`, baseline only), scratch `SQUILL_DATA_DIR`, a SQLite connection from `tools/visual` (`New-VisualProfile.ps1`). Fake CLIs written in the scratch folder, never a real CLI:
  - `fake-ok.cmd`: `@echo off`, `more > nul` (reads the whole stdin), `echo SELECT name FROM people;`
  - `fake-fail.cmd`: `@echo off`, `more > nul`, `echo Please sign in first 1>&2`, `exit /b 1`
  - `fake-slow.cmd`: `@echo off`, `ping -n 60 127.0.0.1 > nul`
  Steps: choose `Claude Code (CLI)` (command row shows "not found" unless installed; type the `fake-ok.cmd` path), see the notice; choose `Codex (CLI)` and see the tools warning; set the custom command to `fake-ok.cmd` with arguments `--model {model}`, model `test`; `Turn on` shows the CLI consent (third-party and tools lines), `Cancel` keeps it off, `Turn on` turns it on; edit the arguments: it turns off with the message; turn on again; `Test` shows the preview with the command section, `Send` shows the fake's reply as the test result; in a query tab, Generate: preview (command line, CLI note, sections, summary), `Enter` cancels (the fake is not run: check no `cmd.exe` child appeared), `Send` inserts the reply in the transcript; switch to `fake-fail.cmd`: the failed line with "Please sign in first" and the sign-in hint; `fake-slow.cmd` with timeout 10: the timeout line after about 10 s and no `ping.exe` left (`Get-Process ping` empty); `Stop` during `fake-slow.cmd` gives `Stopped` and no `ping.exe` left; a path that does not exist: the not-found reason in the panel. Dark French and light English captures of the settings page (CLI chosen), the consent, the preview and the panel error; read every PNG. A step that cannot be driven is written `not driven (<why>)`.
- [ ] Recipe 2 and 3 acceptance (WinUI); close the app, remove the scratch folder, `dotnet build-server shutdown`.

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, tests green, AOT check baseline only, the drive steps seen or `not driven (<why>)`, no real CLI started by the card.

## Risks
- `more` waits for stdin end: if the provider did not close stdin the fake hangs until the timeout, which is exactly the bug this would reveal (P24-03 closes it).
- One `ContentDialog` per `XamlRoot`: the consent and the test preview belong to the Settings window's root (P23-03 rule).

## Suggested commit message
Let WinUI users pick an AI CLI in the assistant settings and show its command in the preview
