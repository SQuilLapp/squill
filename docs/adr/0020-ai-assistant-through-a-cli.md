# ADR 0020 - AI assistant through a local AI CLI

- Status: accepted
- Date: 2026-12-15
- Cards: [P24-03](../tasks/phase-24/P24-03-platform-bounded-process-runner.md) to [P24-08](../tasks/phase-24/P24-08-avalonia-cli-assistant-and-docs.md)

## Context

The owner asked that the assistant of [ADR 0019](0019-ai-assistant.md) can use an AI command-line program already installed and signed in on the machine (Claude Code, Codex, Gemini CLI), so that users who already pay for such a CLI need no API key. Yaapic, the owner's other app, has no equivalent (only HTTP providers), so nothing was reused.

## Decision

- **A new provider kind `Cli`**; `IAssistantProvider` is unchanged. The request is the same privacy-filtered payload as for the HTTP providers (`AssistantContextBuilder`), flattened to one text by `AssistantCliPrompt.Format`; the preview shows that exact text plus the exact command line, and only `Send` runs anything.
- **Standard input only.** The text is written to the program's standard input as UTF-8 without a BOM and never put on the command line: arguments are visible to every process of the machine and limited in length, and quoting a prompt for a shell is a source of injection.
- **No shell.** One shared Platform runner starts the program with an argument list. For a `.cmd` or `.bat` shim (which Windows runs through `cmd.exe`) a guard refuses arguments that `cmd.exe` would interpret. The only placeholder in the argument template is `{model}`.
- **Empty temporary working directory**, created for the run and deleted afterwards, so a CLI with file tools does not see the user's folders by accident.
- **Timeout and kill tree.** `CliTimeoutSeconds` (default 120, 10 to 600); the timeout and `Stop` kill the whole process tree. Output is bounded; stderr is kept (4,000 characters) to explain a failure such as "not signed in".
- **Presets** (`AssistantCliPresets`): Claude Code passes the flags that turn its tools off; Codex (read-only sandbox) and Gemini cannot fully do so and the settings page and the consent say it. **The Claude Code flags were checked against `claude --help`. The Codex and Gemini flags are NOT verified: neither CLI was installed where the cards were built, so they are plausible defaults, editable by the user, and may be wrong for a given version.**
- **Turn-off on change.** Changing the provider kind, the command or the arguments turns the assistant off until it is turned on again with the consent, because the consent covers a specific program.
- **Consent wording.** The consent and the settings notice say the CLI is a third-party program that sends the confirmed text to its own service under its own account, terms and retention policy, and warn about the tools of Codex and Gemini.
- **No secret.** SQuilL stores no key for a CLI; the CLI keeps its own sign-in. A bare program name is looked up on `PATH` by `Detect`; the command is stored as a full path.
- **Failures** (not found, failed or not signed in, timeout, stopped) are system lines in the panel; token counts are unknown for a CLI.

## Consequences

- What the CLI does with the text (its own tools, retention, logging) is outside SQuilL's control; the notice is the only mitigation.
- Token counts and costs are unknown.
- Flags may drift with CLI versions; the arguments are user-editable for that reason.
- Preset matching goes by arguments, so a custom command whose arguments equal a preset's is shown under that preset's name.
- Not driven with a real CLI by the cards (only fake `.cmd` programs), and never on Linux or macOS (the `sh` branches of the runner and its tests were not run).
