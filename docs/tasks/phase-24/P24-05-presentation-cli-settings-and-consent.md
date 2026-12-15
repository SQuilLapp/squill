# P24-05 - Presentation: CLI presets, detection, turn-on rules and consent

Status: done
Depends on: P24-04

## Goal
Give the settings page what it needs to choose an AI CLI: CLI presets next to the HTTP presets of P23-01, a "Detect" lookup of the program on `PATH`, the command, argument and timeout fields, the third-party notice, and the phase 23 `Turn on` flow adapted to a CLI (no key, a command that exists, a consent that says plainly the program is not SQuilL's). No head code.

Exists today (after P23-01 and P24-04):
- `src/Squill.Presentation/Assistant/AssistantSettingsViewModel.cs`: `Settings`, `HasKey`, `TestResult`, `LoadAsync`, `UpdateAsync`, `SetKeyAsync`, `PrepareTest`, `SendTestAsync`; from P23-01 `IsEnabled`, `StatusText`, `ErrorText`, `TurnOnAsync(confirm, ct)`, `TurnOffAsync`, `Presets` (`AssistantPreset(Name, Provider, BaseUrl)`), `SelectedPreset`, `ApplyPresetAsync`, and `AssistantConsent.Build(settings)`.
- Platform (P24-04): `AssistantProviderKind.Cli`, `AssistantSettings.CliCommand` / `CliArguments` / `CliTimeoutSeconds` / `IsCli`, `AssistantCliPresets.All` (`AssistantCliPreset(Name, Program, Arguments, DisablesTools)`), `NativeBackupTools.Find`.

## Design decisions (final)
1. **Presets.** `AssistantPreset` gains `AssistantCliPreset? Cli = null`. `Presets` lists the HTTP presets of P23-01, then one entry per `AssistantCliPresets.All` item with `Provider = Cli` (names `Claude Code (CLI)`, `Codex (CLI)`, `Gemini CLI`, and `assistant.settings.preset.customCommand` for the custom one), then the HTTP `Custom`. `SelectedPreset` for a `Cli` setting: the CLI preset whose `Arguments` equal `CliArguments`, else the custom command.
2. **Detection.** The view-model takes an optional `Func<string, string?> findCommand` (default `NativeBackupTools.Find`; tests pass a fake). `ApplyPresetAsync` of a CLI preset stores `Provider = Cli`, `CliArguments = preset.Arguments` and `CliCommand = findCommand(preset.Program) ?? ""` (custom command: keeps the current command). `DetectCommand()` re-runs the lookup for the selected preset and stores the path when found. `CommandStatusText`: `assistant.cli.found` with the path when `CliCommand` is a file that exists, `assistant.cli.notFound` with the program name otherwise, empty for HTTP. Nothing is started: detection only looks at files.
3. **Fields.** `UpdateAsync` already stores any change; the heads write `CliCommand`, `CliArguments`, `CliTimeoutSeconds` through it. `IsCli` (for the heads to swap rows), `ThirdPartyText` (`assistant.cli.thirdParty`, for every CLI) and `ToolsWarningText` (`assistant.cli.toolsWarning` when the selected CLI preset has `DisablesTools = false`, which includes the custom command; empty otherwise).
4. **A changed command turns the assistant off.** While `Enabled`, a change of `Provider`, `CliCommand` or `CliArguments` stores `Enabled = false` in the same `UpdateAsync` and sets `ErrorText` to `assistant.cli.turnedOff`: the user turns it on again and sees the consent for the new program. HTTP base URL changes keep phase 23 behaviour (phase open question 3).
5. **Turn on for a CLI.** `TurnOnAsync`: `assistant.settings.needModel` when the model is empty (as for HTTP); `assistant.cli.needCommand` when `CliCommand` is empty; `assistant.cli.notFound` when it is not an existing file; **no key check**; then the consent. `AssistantConsent.Build` for a CLI: `assistant.consent.sentToCli` with the program's file name, then `sent`, `neverSent`, `preview`, `assistant.consent.cliThirdParty`, `assistant.consent.cliTools` only when tools are not disabled (decision 3), and `retention`. Turn off unchanged.
6. **Test button.** Unchanged flow (`PrepareTest` builds the one-word request, the head shows its preview, `SendTestAsync` sends it); with a CLI it runs the program once with that text on stdin. `TestResult` for `CommandNotFound`, `CommandFailed` and `Timeout` uses the texts of P24-06 (`assistant.cli.error.*`) through one shared mapping method added here: `AssistantErrorText.For(AssistantException ex, AssistantSettings s)` (Presentation, static), returning `ex.Message` for the other kinds as today.
7. **Texts.** The settings and consent keys of the phase 24 text table, EN and FR.

## Out of scope
- Panel readiness, errors in the panel and the preview (P24-06). Head code (P24-07, P24-08). A file picker for the command (phase open question 7), environment variables, a working directory setting, model lists.

## Tasks
- [x] Tests first in `tests/Squill.Presentation.Tests/Assistant/AssistantSettingsViewModelTests.cs`: presets list order and names; applying the Claude preset with a fake finder stores `Cli`, its arguments and the found path, and with a finder returning `null` stores an empty command and `CommandStatusText` "not found"; custom command keeps the command; `SelectedPreset` after a hand-edited argument is the custom command; `ToolsWarningText` empty for Claude, set for Codex, Gemini and custom; `ThirdPartyText` set for every CLI, empty for HTTP; changing `CliCommand`, `CliArguments` or `Provider` while on stores `Enabled = false` and sets `ErrorText`, changing the model does not; `TurnOnAsync` refuses an empty model, an empty command, a missing file (temp path that does not exist), does not ask for a key, shows the CLI consent body (third-party line present, tools line only when tools are not disabled, no "sent to {host}" line), cancelled stores nothing, accepted stores `Enabled`; `SendTestAsync` with a fake provider throwing `CommandFailed` shows the localized text. See them fail.
- [x] Implement 1 ... 7. UiText EN and FR; catalog parity and string scanner green.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` and `Squill.Windows.slnx` 0 warnings, tests green, XML doc grep clean, no process started by the view-model (grep: no `BoundedProcessRunner` in Presentation outside `AppComposition`).

## Risks
- The P23-01 "needKey" check must not fire for a CLI: a test covers it.

## Suggested commit message
Offer AI CLIs as assistant presets with detection, a turn-off on command change and a third-party consent

## Done notes
- Detection is `DetectCommandAsync(ct)` (it stores the path, so it is async), not `DetectCommand()`. `ApplyPresetAsync` of the custom command keeps the command and sets empty arguments; applying the already selected CLI preset is a no-op (does not erase hand-edited arguments).
- CLI preset display names: `Claude Code (CLI)`, `Codex (CLI)`, `Gemini CLI` (from `AssistantCliPresets` names, suffix added in `AssistantPreset.All`); `AssistantPreset.CliPresetFor(settings)` gives the matching CLI preset, used by the consent and the warning texts.
- `AssistantErrorText.For` also maps `Timeout` (for a CLI) with the time limit; the `assistant.cli.error.*` keys were added here, the `assistant.preview.*` keys are left to P24-06.
- Codex and Gemini flags are still unverified. `AppComposition` provider factory is now a switch expression.
