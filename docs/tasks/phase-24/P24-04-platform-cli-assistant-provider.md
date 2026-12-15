# P24-04 - Platform: an assistant provider that runs a locally installed AI CLI

Status: done
Depends on: P24-03, P23-01

## Goal
Let the assistant answer through an AI command-line program the user has already installed and signed in to (Claude Code, Codex, Gemini CLI, or any command), instead of an HTTP API with a key. The provider writes the same privacy-filtered request the preview shows to the program's standard input and reads the reply from its standard output. The provider contract `IAssistantProvider` does not change; a provider kind, settings fields, presets and two error kinds are added.

Exists today (checked in the code at `97eeb7a`, plus what P23-01 adds):
- `src/Squill.Platform/Assistant/`: `IAssistantProvider.CompleteAsync(AssistantRequest, ct)`, `AssistantRequest(System, Messages, MaxOutputTokens)`, `AssistantReply(Text, InputTokens?, OutputTokens?)`, `AssistantErrorKind` (`Disabled`, `NotConfigured`, `Unauthorized`, `RateLimited`, `ServerError`, `Timeout`, `Network`, `BadResponse`), `AssistantProviderKind` (`OpenAiCompatible`, `Anthropic`), `AssistantSettings` (`Enabled`, `Provider`, `BaseUrl`, `Model`, `SendSampleRows`, `MaxSchemaTables`, `IsLocal`, `Clamp`), `AssistantProviderBase` (HTTP), `AssistantContextBuilder.Build` and `AssistantPayloadPreview` (`Request`, `Settings`, `Text` = system + messages joined by blank lines, `ConfirmAndSend` = the only place a request is sent). After P23-01: `AssistantSettings.EffectiveBaseUrl`, `AssistantPayloadPreview.Parts`.
- `src/Squill.Presentation/AppComposition.cs` line ~122: the provider factory `a => a.Provider == Anthropic ? new AnthropicProvider(...) : new OpenAiCompatibleProvider(...)`.
- `src/Squill.Platform/Settings/SettingsJsonContext.cs`: source-generated, `UseStringEnumConverter = true` (a new enum value is stored as its name).
- `NativeBackupTools.Find(name)`: looks a program up on `PATH` with `PATHEXT` (also in the database install folders on Windows; harmless here).
- After P24-03: `BoundedProcessRunner`, `BoundedProcessRequest`, `SplitArguments`, the batch file guard.
- Yaapic (`D:\yaapic`, read-only) has **no** CLI provider: its assistant speaks only the Anthropic and OpenAI-compatible HTTP APIs (`Yaapic.Core/Ai/AiProviderKind.cs`); its `ProcessSecretTool` uses the same no-shell, argument-list, kill-tree pattern as SQuilL. Nothing to reuse.

## Design decisions (final)
1. **Kind.** `AssistantProviderKind.Cli`: "a program installed on this machine, run without a shell; the request goes to its standard input, the reply is its standard output".
2. **Settings.** `AssistantSettings` gains `CliCommand = ""` (full path of the program), `CliArguments = ""` (argument template), `CliTimeoutSeconds = 120`; `Clamp` forces the timeout into 10 ... 600; `IsCli => Provider == Cli`. No secret: the CLI keeps its own sign-in; `SecretKeys` is not touched for `Cli`. A `settings.json` written before this card loads with the defaults (test).
3. **Presets.** `AssistantCliPreset(string Name, string Program, string Arguments, bool DisablesTools)` and `AssistantCliPresets.All` (static, Platform, so the provider tests and the UI share the flags):

| Name | Program | Arguments | DisablesTools |
|---|---|---|---|
| Claude Code | `claude` | `-p --output-format text --model {model} --tools "" --strict-mcp-config --no-session-persistence` | true |
| Codex | `codex` | `exec --model {model} --sandbox read-only --skip-git-repo-check --color never -` | false (read-only sandbox, its shell tool cannot be turned off) |
| Gemini CLI | `gemini` | `--model {model}` | false |
| Custom command | (empty) | (empty) | false |

   Every flag above is from the CLIs' public documentation as known when this card was written and is **not verified here**. In this card, if a CLI is installed on the machine, run `<program> --help` (only `--help`, never a prompt) and drop any flag it does not list; if a preset can then no longer turn its tools off, set `DisablesTools = false`. Write what was checked, and what could not be (CLI not installed), in the Done notes. The tests never run a real CLI.
4. **What is written to stdin.** `AssistantCliPrompt.Format(AssistantRequest r)`: `r.System`, a blank line, then for each earlier message `User:` or `Assistant:` on its own line followed by the content and a blank line, then the last message content. Without history this is exactly today's `AssistantPayloadPreview.Text`. **The prompt is never put in an argument** (no `{prompt}` placeholder): no command-line length limit, nothing visible in the process list, no `cmd.exe` parsing of user or schema text.
5. **Arguments.** `AssistantCliInvocation.Resolve(AssistantSettings s)` returns `(string Program, IReadOnlyList<string> Arguments)`: `SplitArguments(s.CliArguments)`, then `{model}` replaced inside any argument by `s.Model`. The model must match `^[A-Za-z0-9._:/@-]+$`, else `NotConfigured` ("The model name has characters a command line cannot take."). Any other `{...}` gives `NotConfigured` ("Unknown placeholder {x}."). A relative `CliCommand` is resolved with `NativeBackupTools.Find`; not found gives `CommandNotFound`.
6. **Preview = what is sent.** `AssistantPayloadPreview` for a `Cli` setting: `Text` = `AssistantCliPrompt.Format(Request)` (the exact stdin) and new `CommandLine` (`string?`, the resolved program and arguments for display, an argument with a space or empty shown in double quotes; `null` for HTTP providers). `ConfirmAndSend` stays the only send path. `Parts` (P23-01) are unchanged (they describe the request; the CLI text only adds the role lines).
7. **Provider.** `CliAssistantProvider(AssistantSettings settings, IBoundedProcessRunner runner)` implements `IAssistantProvider`: `Disabled` when off; `NotConfigured` when the model or the command is empty; resolves the invocation; creates a fresh empty folder `Path.Combine(Path.GetTempPath(), "squill-assistant", <guid>)` as the working directory (the CLI's own file tools, where they cannot be turned off, see an empty folder, not the user's scripts) and deletes it afterwards (best effort, also after a kill); runs with `StandardInput` = the formatted text, `Timeout` = `CliTimeoutSeconds`, `MaxOutputChars` = 1,000,000. Mapping: `StartFailed` -> new `AssistantErrorKind.CommandNotFound`; `UnsafeArgument` -> `NotConfigured`; `TimedOut` -> `Timeout`; exit code not 0 -> new `AssistantErrorKind.CommandFailed`, message `"The command exited with code {n}."` plus the first 500 chars of stderr on a new line (stdout is never put in the message); empty stdout -> `BadResponse`; `OutputTruncated` -> `BadResponse` ("The reply is longer than 1,000,000 characters."); caller cancel -> `OperationCanceledException` (tree killed by the runner). Reply: `new AssistantReply(stdout.Trim(), null, null)` (token counts unknown: the text output has none).
8. **Composition.** The factory in `AppComposition` adds `Cli => new CliAssistantProvider(a, new BoundedProcessRunner())`. No other composition change.
9. **AOT.** No reflection, no new package, regexes through `[GeneratedRegex]`, JSON untouched except the record fields (already source-generated).

## Out of scope
- Any UI, readiness, consent or text (P24-05 ... P24-08). Streaming output, reading token counts (JSON output modes), resuming the CLI's own session (`--continue`, `--resume`), multi-turn tool use, model lists, user-defined environment variables, a configurable working directory, Linux / macOS runs (the code is portable; not driven).

## Tasks
- [x] Tests first, `tests/Squill.Platform.Tests/Assistant/CliAssistantProviderTests.cs` with a fake runner (records the request) and, for the end-to-end cases, the real `BoundedProcessRunner` with a fake CLI (`powershell.exe` / `sh` scripts written by the test into a temp folder; never `claude`, `codex` or `gemini`): stdin equals `preview.Text` exactly (the fake echoes stdin; with and without history); `{model}` replaced; bad model characters and an unknown placeholder refused before any start; the prompt is in no argument (scan the recorded request); the working directory is a new empty folder under `squill-assistant` and is gone after the call, also after a timeout; exit code 1 with stderr gives `CommandFailed` with the code and the stderr start, never stdout; missing program gives `CommandNotFound`; timeout gives `Timeout`; empty output and over-long output give `BadResponse`; disabled and empty model refused without starting anything; `CommandLine` of the preview shows the resolved program and arguments, and is `null` for HTTP. `AssistantCliPrompt.Format` without history equals the HTTP preview `Text`. Settings: old JSON without the new fields loads `CliTimeoutSeconds = 120`, `Cli` round-trips by name, `Clamp` 5 -> 10 and 9999 -> 600. Presets: every preset's arguments split, contain `{model}` at most once and pass the batch file guard.
- [x] Implement 1 ... 9; check the preset flags with `--help` where a CLI is installed.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` and `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings (the heads still build; they do not show `Cli` yet), tests green, `AssistantPayloadPreview.ConfirmAndSend` still the only send path (grep), no `ProcessStartInfo` in `Assistant/` (the runner is the only place).

## Risks
- A CLI that waits for a terminal (interactive sign-in) would hang: the timeout and the kill tree are the guard; P24-06 shows the "sign in from a terminal" hint.
- Flags of third-party CLIs change between versions: the presets are defaults the user can edit, and the Done notes say which were verified.

## Suggested commit message
Add an assistant provider that runs a locally installed AI CLI with the previewed text on stdin

## Done notes
- Flags checked with `claude --help` (installed here): `-p/--print`, `--output-format text`, `--model`, `--tools ""` (help: `Use "" to disable all tools`), `--strict-mcp-config`, `--no-session-persistence` (only with `--print`) all confirmed. `codex` and `gemini` are not installed on this machine: their flags are **not verified** and kept as written (defaults the user can edit; `DisablesTools = false` for both). No real prompt was sent.
- `AssistantPayloadPreview.CommandLine` is `null` for HTTP providers and also when the command cannot be resolved (nothing to display). The model is only validated when the template contains `{model}`; an empty model is always `NotConfigured`.
- Tests use a fake runner plus one real fake CLI (PowerShell on Windows, `sh` elsewhere; the `sh` branch is not run here). No head shows `Cli` yet (P24-05 onwards).
