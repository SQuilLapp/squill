# P23-05 - Avalonia: Yaapic-style preview, fix review and turn-on flow; docs

Status: todo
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
- [ ] Tests first in `AssistantUiTests.cs` (headless): the preview window shows one expander per `Sections` entry in order with the summary and, on Production, the warning first; `Enter` closes it without sending (fake provider sees no call); the review window holds two `DdlPane`s and `Apply fix` replaces the failed statement; the settings page refuses `Turn on` without model (error text shown), the consent window's `Cancel` keeps `Enabled` false, `Turn on` stores it, `Turn off` keeps provider and model; a local preset hides the key row; the panel's gear opens the settings on the AI page.
- [ ] Implement; docs; catalog clean-up.
- [ ] Recipe 3 drive on the published Avalonia exe against the fake server, the same steps as P23-03 (the preview and review are real windows: capture them); dark French and light English; differences with the WinUI captures and Yaapic's PNGs in the Done notes.
- [ ] Recipe 2 and 3 acceptance (Avalonia), plus `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` (the catalog clean-up touches both heads).

## Acceptance criteria
- Build 0 warnings on both solutions, tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive steps seen or `not driven (<why>)`, README / changelog / ADR updated.

## Risks
- Removing a key still read by the WinUI head breaks the used-keys test or a WinUI source-scan test: build and test both solutions before committing.

## Open points (defaults)
- None beyond the phase open questions.

## Suggested commit message
Show the Avalonia AI preview in sections, review a fix in a window, turn the assistant on with a consent, and document the new assistant layout
