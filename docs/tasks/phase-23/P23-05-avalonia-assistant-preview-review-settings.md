# P23-05 - Avalonia: Yaapic-style preview, fix review and turn-on flow; docs

Status: partial
Depends on: P23-03, P23-04

## Goal
The Avalonia twin of P23-03 (preview window in sections, fix review window, settings page with status, `Turn on` / `Turn off`, consent and presets, settings opened on the AI page), then the docs of the whole phase: README, changelog, ADR 0019, and the removal of the UiText keys no head uses any more.

Exists today (checked in the code):
- `src/Squill.App.Avalonia/Views/AssistantPreviewWindow.cs` (a real window, readable by the capture tools, P22-07), `SettingsWindow.axaml(.cs)` (assistant page: enable switch, provider, base URL, model, key, privacy rows, `Test`), `Services/AvaloniaDialogService.cs` (`ShowAsync(title, message, content, buttons...)` helper used by `ConfirmLicenceAsync`), `MainWindow.axaml.cs` (`OpenSettings`, `Head(...)`).
- Docs: README section "AI assistant (optional)", `CHANGELOG.md` unreleased section, `docs/adr/0019-ai-assistant.md`, `docs/release.md` privacy paragraph.
- After P23-01 ... P23-04: the shared view-models, the Avalonia panel, the WinUI dialogs to mirror.

## Design decisions (final)
- Same content, texts and rules as P23-03 (read its Design decisions); Avalonia specifics only:
  - Preview: `AssistantPreviewWindow` rebuilt from `AssistantPreviewViewModel` (warning, header, one `Expander` per section with a read-only mono `TextBox`, summary, note; `Send` class `primary`, `Cancel` default; `Enter` cancels; `Escape` cancels).
  - Fix review: new `Views/AssistantReviewWindow.cs`, a modal window owned by the main window, two column headers over the two linked `DdlPane`s moved out of the proposal card, `Apply fix` (`primary`) and `Cancel`; same diff direction check and test as P23-03.
  - Settings page: status row with `Turn on` / `Turn off`, presets in the provider `ComboBox`, key `TextBox` with `PasswordChar` and a reveal toggle (Avalonia's `RevealPassword`), key row hidden for a local URL; the consent shown by the Settings window as a modal child window (title, scrollable wrapped text, `Turn on` `primary`, `Cancel`) passed to `TurnOnAsync`.
  - `assistant.settings` palette action through `Head(...)`; `OpenSettings` takes the initial page.
- **Docs.** README "AI assistant (optional)": the panel on the right (`Ctrl+Shift+I`, sparkle button), conversation per query tab, `Turn on` with the consent, presets, preview in sections, the fix review; the privacy rules unchanged. `CHANGELOG.md` one line under unreleased. ADR 0019: a "UI (phase 23)" paragraph listing the Yaapic-derived layout, what was not adopted and why (phase 23 section, not-adopted list), and the licence note (Yaapic MIT; nothing copied). `docs/release.md` privacy paragraph only if its wording contradicts the consent text.
- **Catalog clean-up.** Remove the keys no head uses any more (expected: `assistant.button`, `assistant.settingsLink`, `assistant.sampleRows`, `assistant.preview.size`, `assistant.settings.enableTitle`, `assistant.settings.enableDesc`, possibly `assistant.generate`); the used-keys test decides.

## Out of scope
- WinUI. Anything in the phase's not-adopted list.

## Tasks
- [x] Tests first in `AssistantUiTests.cs` (headless): the preview window shows one expander per `Sections` entry in order with the summary and, on Production, the warning first; `Enter` closes it without sending (fake provider sees no call); the review window holds two `DdlPane`s and `Apply fix` replaces the failed statement; the settings page refuses `Turn on` without model (error text shown), the consent window's `Cancel` keeps `Enabled` false, `Turn on` stores it, `Turn off` keeps provider and model; a local preset hides the key row; the panel's gear opens the settings on the AI page.
- [x] Implement; docs; catalog clean-up.
- [ ] (not done: the Windows session was locked) Recipe 3 drive on the published Avalonia exe against the fake server, the same steps as P23-03 (the preview and review are real windows: capture them); dark French and light English; differences with the WinUI captures and Yaapic's PNGs in the Done notes.
- [x] Build, tests and AOT check of Recipe 2 and 3 acceptance (Avalonia), plus `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` (the catalog clean-up touches both heads).

## Acceptance criteria
- Build 0 warnings on both solutions, tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive steps seen or `not driven (<why>)`, README / changelog / ADR updated.

## Risks
- Removing a key still read by the WinUI head breaks the used-keys test or a WinUI source-scan test: build and test both solutions before committing.

## Open points (defaults)
- None beyond the phase open questions.

## Suggested commit message
Show the Avalonia AI preview in sections, review a fix in a window, turn the assistant on with a consent, and document the new assistant layout

## Done notes
- Implemented: `AssistantDialogWindow` (shared base: primary button plus `Cancel`, `Enter` and `Escape` cancel, never default on the primary); `AssistantPreviewWindow` rebuilt from `AssistantPreviewViewModel` (warning first, header, one `Expander` per section with a read-only mono `TextBox`, summary, note); new `AssistantReviewWindow` (two `DdlPane`s, headers `Failed statement` / `Proposed fix`, `Apply fix` calls `AssistantViewModel.Apply`) and `AssistantConsentWindow`; the proposal card keeps title, SQL and `Review...`. Settings AI page: status line with `Turn on` / `Turn off` (consent window passed to `TurnOnAsync`), provider `ComboBox` of presets, key row (field, save, remove, state, description) hidden for a local URL, error text under the status; `MainWindow.OpenSettings(assistantPage)` serves the gear, `Set up...` and the new palette action `assistant.settings`; `SettingsWindow.ShowAssistantPage()`.
- Diff direction fixed in Avalonia without touching the shared view-model (WinUI reads it): `AssistantReviewWindow.Reversed` swaps source and target, the failed pane is `sourceSide: false` (red `-`), the fix pane `sourceSide: true` (green `+`); tested through `CompareFormat.Row`.
- Follow-ups fixed in both heads: `ApplyPresetAsync` clears the stale `ErrorText` (Presentation test), and selecting `Custom` no longer snaps back to the matching preset (WinUI `SettingsWindow.xaml.cs`, Avalonia `SettingsWindow.axaml.cs`).
- Catalog: removed `assistant.button`, `assistant.settingsLink`, `assistant.sampleRows`, `assistant.preview.size`, `assistant.settings.enableTitle`, `assistant.settings.enableDesc` (EN and FR; no head reads them). `assistant.generate` stays (still read by the palette registry).
- Docs: README section rewritten, `CHANGELOG.md` `### Changed` line under Unreleased (`eng/release-notes.ps1 -Version Unreleased` renders it), ADR 0019 paragraph "UI (phase 23)" (adopted, not adopted, licence note). `docs/release.md` privacy paragraph already matches the consent text: unchanged.
- Tests: `AssistantUiTests` (preview sections, Production warning first, `Enter` / `Escape` cancel, `Send` sends; review window panes, directions, `Apply fix` and `Cancel`; settings turn-on flow with consent cancel and accept, `Turn off` keeps the provider and model, local preset hides the key row, `Custom` stays; opens on the AI page; gear and `Set up...` run the hook), Presentation 2237 / Avalonia 277 / WinUI 245, 0 failures (two timing tests, `SchemaComparerTests.Compare_FiveThousandTables_UnderOneSecond` and `JoinRowsTests.LargeSchemaStaysInteractive`, failed once while the whole solution ran in parallel and pass alone).
- Verified: `Squill.slnx` and `Squill.Windows.slnx` build with -warnaserror, 0 warnings; `eng/check-aot-warnings.ps1 -Head Avalonia` and `-Head WinUI` baseline only (6 each).
- Not driven (why the status is `partial`): the published-exe drive against the fake server, the captures (dark French, light English) and the comparison with the WinUI captures and Yaapic's PNGs. The Windows session was locked (foreground window `LockApp`, `LogonUI` running) for the whole drive window, so `Drive-Window.ps1` could not focus any window. Not checked in a published AOT exe: that `DdlPane` renders inside the modal review window (headless tests only), the reveal-password button of the key `TextBox` (Avalonia's theme template, `PasswordChar` set), and the window sizes (preview 760 x 640, review 820 x 520, consent 560 x 460). Remaining drive: the steps of P23-03, with `Review...` instead of the dialog.
- `Ctrl+Z` after `Apply fix` (not fixed, recorded): `AssistantViewModel.Apply` sets `ISqlEditor.Text`, and the Avalonia editor implements that with `ResetText`, which drops the undo history. A real fix needs a range replace on `ISqlEditor` implemented over LoomEditor's edit API in both heads (plus the stub editor): for the debug phase.
- Drive debt, partly paid by P24-08 (published AOT exe, local fake OpenAI-style server on 127.0.0.1, dark/French and light/English): palette action `assistant.settings` and the panel gear open Settings on the AI page; preset combo (state read through the page, popups are invisible), key row hidden for a local URL; consent window, Cancel keeps it off, Turn on; HTTP preview in sections (`Vers 127.0.0.1, modele fake`), `Enter` cancels, `Send` shows the fake's reply as the test result; `Fix with AI`: preview, `Review...` window, `DdlPane` renders inside the modal window in the AOT exe, failed statement left red `-`, fix right green `+`, `Apply fix` replaces the statement in the editor. STILL not driven, so the status stays `partial`: `Turn off` in the exe, the `Set up...` entry point, the key row shown for a remote provider (and its reveal button), the comparison with the WinUI captures and Yaapic's PNGs.
