# P22-07 - AI assistant: sample rows tick and fix diff rows (Avalonia), docs

Status: todo
Depends on: P22-05, P22-06

## Goal
Same as P22-06 in the Avalonia head, then the docs: the assistant now offers the sample rows choice and the fix diff in both heads.

Exists today (checked in the code):
- `src/Squill.App.Avalonia/Views/AssistantPanel.cs` (code-built, row under the editor), `AssistantPreviewWindow.cs`; `src/Squill.App.Avalonia/Controls/DdlPane.cs` (same API as WinUI: `DdlPane(bool sourceSide)`, `Lines`, `Scrolled`, `Follow`).
- Headless tests: `tests/Squill.App.Avalonia.Tests/AssistantUiTests.cs` (P21-96).
- Docs: README "AI assistant (optional)" section, `docs/release.md` privacy paragraph, `docs/adr/0019-ai-assistant.md` line "sample rows need the setting **and** a per-request choice (the heads do not offer that choice yet)".

## Design decisions (final)
- Same controls and rules as P22-06 (two linked `DdlPane`s capped at 12 rows, the `Include sample rows (5)` check box visible only while `CanIncludeSampleRows`), same UiText keys.
- Avalonia popups are invisible to the capture tools (recipe 3): check the preview content through the view-model in the headless test.

## Out of scope
- WinUI.

## Tasks
- [ ] Tests first in `AssistantUiTests.cs`: the check box is hidden while `CanIncludeSampleRows` is false and toggles `IncludeSampleRows`; with a non-empty `Diff` the panel holds two `DdlPane`s whose `Lines` are the diff.
- [ ] Implement.
- [ ] Drive (recipe 3) against the fake server, as P22-06; captures dark / French and light / English.
- [ ] Docs: README assistant section (sample rows choice, fix diff), ADR 0019 line updated (the heads offer the choice), `CHANGELOG.md` line under unreleased.
- [ ] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- Recipe 2 and 3 acceptance; docs updated.

## Risks
- None beyond P22-06.

## Suggested commit message
Show the AI fix diff and the sample rows choice in the Avalonia assistant panel
