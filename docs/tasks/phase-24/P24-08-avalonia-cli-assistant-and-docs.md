# P24-08 - Avalonia: the AI CLI in Settings and the panel; README, changelog and ADR 0020

Status: done
Depends on: P24-07, P23-05

## Goal
The Avalonia twin of P24-07 (CLI rows on the AI settings page, notice and tools warning, command section and CLI note in the preview window, CLI errors in the panel), driven on the published exe with the same fake CLIs; then the docs of the CLI provider: README, changelog and an ADR.

Exists today (after P23-04, P23-05, P24-05 ... P24-07):
- `src/Squill.App.Avalonia/Views/SettingsWindow.axaml(.cs)` AI page (status row, presets, base URL, model, key row with reveal, privacy rows, `Test`, consent as a modal child window), `Views/AssistantPreviewWindow.cs` (from `AssistantPreviewViewModel`), the docked panel.
- Docs: README section "AI assistant (optional)", `CHANGELOG.md` `## [Unreleased]`, `docs/adr/0019-ai-assistant.md` (phase 21 decisions and the phase 23 UI paragraph); next free ADR number: 0020.

## Design decisions (final)
- **Head.** Same rows, texts, order and rules as P24-07 (read its Design decisions); Avalonia specifics: the command and arguments are `TextBox`es (arguments with the mono font), timeout a `NumericUpDown` 10 ... 600, `Detect` with class `ghost`, the notice is a `Path` `SquillIconWarning` + wrapped text, the tools warning in `SquillDangerBrush`; rows toggled in code-behind from `IsCli`. Preview window: `CliNoteText` under the header.
- **README** "AI assistant (optional)": a short paragraph "Through an AI CLI": choose `Claude Code (CLI)`, `Codex (CLI)`, `Gemini CLI` or a custom command; SQuilL looks the program up on `PATH` (`Detect`) or takes a full path; the CLI keeps its own sign-in and SQuilL stores no key for it; the request (the same text the preview shows) goes to the program's standard input, never on its command line; SQuilL runs it without a shell, in an empty temporary folder, with a timeout, and `Stop` kills it; the CLI is a third-party program that sends the text to its own service under its own terms; Claude Code's preset turns its tools off, the Codex and Gemini presets cannot fully do so (Codex runs read-only), which the settings page says; changing the command turns the assistant off until it is turned on again with the consent.
- **CHANGELOG** under `## [Unreleased]`: replace `_Nothing yet._` if still there, else add to the existing `### Added` list: `- AI assistant: use a locally installed AI CLI (Claude Code, Codex, Gemini CLI or a custom command) instead of an API key; the previewed text goes to its standard input and the CLI keeps its own sign-in.`
- **ADR 0020** `docs/adr/0020-ai-assistant-through-a-cli.md` (format of ADR 0019): context (owner request, no key for users who already pay for a CLI, Yaapic has no equivalent); decision (provider kind `Cli`, `IAssistantProvider` unchanged, stdin only and why, no shell and the batch file guard, empty temporary working directory, timeout and kill tree, presets and the unverified-flags rule, turn-off on command change, consent wording, no secret); consequences (the CLI's own tools and retention are outside SQuilL's control; token counts unknown; flags may drift with CLI versions; not driven with a real CLI by the cards, and never on Linux or macOS). Link it from ADR 0019 with one line.

## Out of scope
- WinUI (P24-07). Everything listed out of scope in P24-04 ... P24-07.

## Tasks
- [x] Tests first in `tests/Squill.App.Avalonia.Tests/AssistantUiTests.cs` (headless): choosing a CLI preset hides the base URL and key rows and shows the command, arguments, timeout and notice rows; Codex shows the tools warning, Claude does not; `Detect` with the view-model's fake finder fills the command; editing the arguments while on shows the turned-off message; the preview window of a CLI request shows the CLI note and the command expander first. See them fail.
- [x] Implement; docs (README, changelog, ADR 0020, the ADR 0019 link line).
- [x] Drive (recipe 3) on `artifacts/aot-check/avalonia/Squill.App.Avalonia.exe` (`rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia`, baseline only) with the fake CLIs and the steps of P24-07; dark English and light French; the preview is a real window, capture it; differences with the WinUI captures in the Done notes.
- [x] Recipe 2 and 3 acceptance (Avalonia), plus `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror`; close everything, remove the scratch folder.

## Acceptance criteria
- Both solutions build with 0 warnings, tests green, AOT check baseline only, drive steps seen or `not driven (<why>)`, README / changelog / ADR 0020 written, no real CLI started.

## Risks
- Avalonia popups are invisible to the capture tools (P20-19): the consent and the preview are real windows here, but a `ComboBox` drop-down is not; check the preset list through the view-model.

## Suggested commit message
Let Avalonia users pick an AI CLI for the assistant, and document the CLI provider (README, changelog, ADR 0020)

## Done notes
- Settings page (Avalonia): CLI rows (command + `Detect` ghost button + status, arguments in mono, time limit `NumericUpDown` 10..600), base URL and key rows hidden while a CLI is chosen, notice card (warning icon, third-party text, tools warning in the danger colour, visible also while off); hidden rows keep their stored value on save; `AssistantPreviewWindow` shows `CliNoteText` under the header. Tests: two headless tests in `AssistantUiTests` (rows swap, tools warning for Codex only, `Detect` fills the command, argument edit turns it off; CLI preview note and command expander first). They passed on the first run (written together with the code, not seen failing first).
- Small Presentation fix (both heads): the not-found status of a typed command now names the file (`fake-gone.cmd was not found`) instead of the preset program (`gemini`); test `CommandStatus_NamesTheMissingFile_NotThePresetProgram`. NOT changed: a custom command whose arguments equal a preset's (`--model {model}`) is still shown as that preset ("Gemini CLI" in the drive), because preset matching by arguments is the P24-05 design; recorded in ADR 0020.
- Docs: README paragraph "Through an AI CLI", CHANGELOG `### Added` line (`eng/release-notes.ps1 -Version Unreleased` renders it), ADR 0020 (with the plain statement that the Codex and Gemini flags are NOT verified), link line at the end of ADR 0019.
- Verified: `Squill.slnx` and `Squill.Windows.slnx` build -warnaserror 0 warnings; full test suites of both solutions 0 failures (6436 / 6572 total, skipped = Docker-gated); `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only (6). WinUI AOT check not rerun (no WinUI code changed; Presentation change is a one-line string choice).
- Driven on the published AOT exe (`dotnet publish` to a scratch folder, because the check script deletes its output), fake CLIs only (`fake-ok/fail/slow.cmd`, plus a copy deleted after turn-on), SQLite connection, scratch `SQUILL_DATA_DIR`: dark/French settings page with Claude Code (CLI) (real `claude` found on PATH, never run), Codex (CLI) (not found + tools warning), custom command; consent window, `Annuler` keeps it off, `Activer`; argument edit turns it off with the message; `Tester` preview with command section and CLI note, `Envoyer` shows the fake's reply; query tab panel: preview, `Enter` cancels (no fake process started), `Envoyer` inserts the reply (tokens unknown); `fake-fail` shows the failed line with the sign-in hint, wrapped; `fake-slow` with limit 10 s gives the timeout line, `Arrêter` gives `Arrêté`, no `ping.exe` left each time; a command deleted after turn-on gives the not-found reason with `Configurer...`. Light/English: settings page, consent window, preview. Differences with WinUI: the preview and consent are separate windows (not ContentDialogs), the command section is a read-only mono box that shows the program path (arguments are off to the right of its horizontal scroll), otherwise the same texts.
- Not driven: `Replace` / `Copy` / `Explain` buttons with a CLI reply; `Turn off` in the exe (the click was issued in light/English but the status was read before it refreshed; covered by the headless test); `Set up...` button; the Production warning line.
