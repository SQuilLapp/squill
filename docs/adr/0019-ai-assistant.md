# ADR 0019 - Optional AI assistant

- Status: accepted
- Date: 2026-12-11
- Card: [P21-96](../tasks/phase-21/P21-96-avalonia-ai-assistant.md) (decisions of P21-92 to P21-96)

## Context

The owner wanted an optional assistant that writes, explains and fixes SQL. A SQL client holds sensitive schemas and data, so the feature has to be explicit about what leaves the machine, and it must not add a mandatory network call or a bundled account.

## Decision

- **Opt-in, off by default** (P21-92). `AssistantSettings.Enabled` is false; with it off no provider is created for a request and the `AI` toolbar button is hidden. Providers: `OpenAiCompatibleProvider` (chat completions shape; a base URL covers Azure OpenAI, Mistral, Ollama, LM Studio) and `AnthropicProvider` (Messages API). The model is free text; no model list is hard-coded. Both use `HttpClient` and source-generated JSON, so Native AOT is unaffected.
- **Key storage**: `SecretKeys.AssistantKey(provider)` in `ISecretStore`; never in `settings.json`, never logged. A loopback base URL may omit the key.
- **Minimal context** (P21-93). `AssistantContextBuilder` sends the dialect, the statement and `CREATE TABLE`-like text of the referenced tables, their foreign key neighbours and other tables up to `MaxSchemaTables` (default 50, 1 to 500). No rows by default; sample rows need the setting **and** a per-request choice (both heads offer it as the `Include sample rows (5)` check box under the setting, and the rows show in the preview). No connection names, hosts, users or paths. Literals are redacted on Production connections.
- **Preview before every send** (P21-93, P21-95, P21-96). `AssistantPayloadPreview` holds the very `AssistantRequest` that `ConfirmAndSend` passes to the provider, with its size, token estimate, provider and base URL; the heads show it in a dialog where only `Send` sends and `Enter` and `Escape` cancel. The settings `Test` button goes through the same preview.
- **The assistant never executes SQL** (P21-94). `AssistantViewModel` produces blocks; `Insert`, `Replace selection`, `Copy` and `Apply fix` only change the editor text. The user runs the statement, with the usual Production confirmation.
- **One view-model, two heads** (P21-94 to P21-96). `AssistantViewModel` and `AssistantSettingsViewModel` live in Presentation; the WinUI and Avalonia heads draw the same panel, preview dialog and settings page in code (no bound item lists, to stay AOT-safe).

## Consequences

- Anything sent is visible first, but once sent it is under the provider's retention policy; a local server is the answer for schemas that must stay inside.
- Both heads draw the fix diff (`AssistantViewModel.Diff`) in the review dialog opened by `Review...` on the proposal card, next to `Apply fix`.
- Not driven by the owner: a real provider (only fake local servers were used), Anthropic, and Linux or macOS.

## UI (phase 23)

Phase 23 reshaped the interface after the assistant of Yaapic (the owner's other app, MIT licence; its layout and texts were read, nothing was copied: no file, asset or code, all controls are built in SQuilL's own code with `UiText` and the theme tokens). Adopted: the panel docked on the right (header with provider line, new conversation, settings and close, a conversation with a right-aligned user bubble, SQL blocks, a token line, context chips, a multi-line input, a sparkle toggle in the toolbar); the preview as `Review what will be sent` with one read-only expander per part of the request (`AssistantPayloadPart`s cover the payload exactly) and a bold size summary; the fix proposal reviewed in its own dialog (failed statement left as removed, proposed fix right as added) before `Apply fix`; the settings page around a status line with `Turn on` / `Turn off`, a consent dialog and provider presets (OpenAI, Anthropic, Mistral, Ollama, LM Studio, Custom). The texts and rules live in Presentation (`AssistantPreviewViewModel`, `AssistantConsent`, `AssistantPreset`, `AssistantSettingsViewModel.TurnOnAsync`), so both heads show the same content. The rules did not move: the preview and `Send` stay mandatory (`Enter` never sends, `Send` is never the default button), Production keeps its warning and redaction, the assistant never runs SQL, the key stays in `ISecretStore`.

Not adopted, and why: a checkbox per part of the preview and the "values hidden" count (the request must be sent as shown; open question 2), Yaapic's switch that turns the preview off (it would break the rule above), `Load models`, cost and token limits, `Retry in N s` and the "Contact host?" prompt before the test (open question 6), a settings dialog separate from the Settings window (open question 1), and Yaapic's two accent buttons in the preview (`Cancel` keeps the default style). The WinUI review dialog uses plain code-built rows because a Win2D canvas inside a `ContentDialog` stayed blank; the Avalonia head uses its own `DdlPane`s in a modal window.

The assistant can also answer through a locally installed AI CLI: see [ADR 0020](0020-ai-assistant-through-a-cli.md).
