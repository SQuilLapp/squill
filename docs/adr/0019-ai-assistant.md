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
- Both heads draw the fix diff (`AssistantViewModel.Diff`) in two linked `DdlPane`s above the reply, next to `Apply fix`.
- Not driven by the owner: a real provider (only fake local servers were used), Anthropic, and Linux or macOS.
