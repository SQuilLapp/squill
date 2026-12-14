# P21-95 - AI assistant (4/5): WinUI panel and settings

Status: done
Depends on: P21-94

## Goal
Show the assistant in the WinUI head: a panel under or beside the editor, the payload preview dialog, and the settings page.

Exists today: the parameters panel under the editor (P18-30) as the docking pattern; `SettingsWindow.xaml`; password boxes in the connection editor.

## Design decisions (final)
- Toolbar button `AI` (hidden when the feature is disabled in Settings), panel with prompt, action buttons, reply (mono SQL blocks with their buttons); the preview as a `ContentDialog` with the exact payload in a read-only scrollable mono box, size and tokens, `Send` (not the default button: `Enter` never sends, phase 15 rule) and `Cancel`.
- Settings page `AI assistant`: enable switch (off), provider, base URL, model, API key (password box, stored in `ISecretStore`), `Test` (sends a one-word prompt after its own preview), the privacy switches with explanations.

## Out of scope
- Avalonia (P21-96).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3) against a local fake server (a small `HttpListener` test host in `tools/` or Ollama if installed); never with a real paid key in the drive.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- None specific.

## Open points (defaults)
- None.

## Suggested commit message
Show the AI assistant panel, preview and settings in the WinUI head

## Done notes
- Presentation: `AssistantSettingsViewModel` (settings page logic, 4 tests), `AssistantViewModel.IsFeatureEnabled` (toolbar entry), `WorkspaceViewModel.AssistantFactory` and `AppServices.Assistant` wired in `AppComposition` (shared HttpClient, provider by kind, clipboard callback from the head). `SettingsViewModel` now keeps the stored `Assistant` block when it saves (it used to overwrite it).
- WinUI: `AssistantPanel` under the editor, `AssistantPreviewDialog` (exact payload, `Send` never default, `Enter` cancels), toolbar `AI` button hidden while the feature is off, settings page `AI assistant`; the `Settings...` link opens the settings window. Not built: the fix diff rows (`AssistantViewModel.Diff`) are not drawn, only the `Apply fix` button.
- Verified: build -warnaserror on `Squill.slnx` and `Squill.Windows.slnx`, all tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline only. Driven on the published exe with a local fake OpenAI-compatible server (`HttpListener`, kept out of the repo): settings page (dark, English), preview (dark English and light French), `Enter` cancelled with no request, `Send` sent exactly one request, reply block, `Insert`. Not driven: the `Test` button send, `Replace selection`, `Copy`, `Explain`, `Fix`, the Production warning line, the no-key and disabled reasons with the `Settings...` link, an Anthropic provider.
- Known limit: at about 960 px of editor width the toolbar is already at its most compact level and the `AI` button covers the `Manual` mode button.
