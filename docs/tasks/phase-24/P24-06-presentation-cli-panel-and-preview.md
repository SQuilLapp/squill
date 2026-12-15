# P24-06 - Presentation: CLI readiness, errors in the panel and the command in the preview

Status: done
Depends on: P24-05

## Goal
Make the query tab's assistant work with a CLI provider: ready without a key, a header that names the program, the CLI failures (not found, failed or not signed in, timeout) shown as readable system lines in the transcript, and a preview that shows the exact command line and the exact text written to the program's standard input, with the third-party notice. No head code.

Exists today (after P23-01, P24-04, P24-05):
- `src/Squill.Presentation/Assistant/AssistantViewModel.cs`: `RefreshAsync` sets `DisabledReason` (`assistant.disabled`; `assistant.noKey` when a non-local provider has no key), `IsReady`, `ProviderText` (`assistant.providerLine` with the provider label and the model); `SendAsync` turns an `AssistantException` into a system entry with `IsError` and `ex.Message`.
- `AssistantPreviewViewModel` (P23-01): `HeaderText` (`assistant.preview.header`, host and model), `WarningText`, `Sections`, `SummaryText`, `NoteText`.
- `AssistantPayloadPreview.CommandLine` and `Text` = the stdin text for a CLI (P24-04); `AssistantErrorText.For` (P24-05).

## Design decisions (final)
1. **Readiness.** For `IsCli`: no key lookup; `DisabledReason` = `assistant.cli.needCommand` when `CliCommand` is empty, `assistant.cli.notFound` (program name) when the file does not exist (a `File.Exists`, no process); otherwise ready as for HTTP. `ProviderText` uses the program's file name without extension as the provider label (for example `claude - sonnet`), through the existing `assistant.providerLine`.
2. **Errors.** `SendAsync` writes `AssistantErrorText.For(ex, settings)` into the error system entry. For a CLI: `CommandNotFound` -> `assistant.cli.error.notFound` (path); `CommandFailed` -> `assistant.cli.error.failed` (program name, then the exception message with the exit code and the stderr start; the text tells the user to run the program once in a terminal to sign in if it asks for it); `Timeout` -> `assistant.cli.error.timeout` (program name, seconds). Other kinds unchanged. The `Stopped` line on cancel is unchanged (the runner killed the program tree).
3. **Preview.** For a CLI, `AssistantPreviewViewModel`: `HeaderText` = `assistant.preview.headerCli` (program file name, model); new `CliNoteText` = `assistant.preview.cliNote` (empty for HTTP), shown by the heads right under the header; a first section titled `assistant.preview.part.command` holding `CommandLine`, expanded; the other sections as P23-01; `SummaryText` counts `Text` (the exact stdin). The Production `WarningText` and `NoteText` are unchanged. Nothing is sent before `Send`, as for HTTP.
4. **Status line.** A CLI reply has no token counts: `StatusText` is `assistant.tokensUnknown` (existing P23-01 behaviour, test only).
5. **Texts.** The panel and preview keys of the phase 24 text table, EN and FR.

## Out of scope
- Head code (P24-07, P24-08). Detecting "not signed in" from a CLI's output (wording differs per CLI and version: the failed text covers it). Streaming, cost, retry.

## Tasks
- [x] Tests first in `AssistantViewModelTests.cs` and the preview view-model tests: a CLI setting with an existing fake file and no key is ready; empty command and missing file give their reasons; `ProviderText` names the program; a fake provider throwing `CommandNotFound`, `CommandFailed` (stderr text kept) and `Timeout` yields system error entries with the localized texts; preview of a CLI request has the header, the note, the command section first and expanded, and a summary equal to `Text.Length`; HTTP previews are unchanged (`CliNoteText` empty, no command section). See them fail.
- [x] Implement 1 ... 5; UiText EN and FR; catalog parity and string scanner green.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` and `Squill.Windows.slnx` 0 warnings, tests green, XML doc grep clean.

## Risks
- `File.Exists` on every refresh: cheap, but keep it out of property getters (only in `RefreshAsync`).

## Suggested commit message
Show CLI readiness, CLI failures and the exact command line in the assistant panel and preview

## Done notes
- A bare program name (no directory) is not checked with File.Exists in RefreshAsync; the run reports CommandNotFound in the panel. Only rooted paths are checked.
- The three preview keys (headerCli, cliNote, part.command) were added to the EN/FR catalogs here.
- Full Squill.slnx and Squill.Windows.slnx suites green; timing tests LargeSchemaStaysInteractive and Compare_FiveThousandTables_UnderOneSecond failed once under parallel load and passed alone.
