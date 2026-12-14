# P22-07 - AI assistant: sample rows tick and fix diff rows (Avalonia), docs

Status: done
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
- [x] Tests first in `AssistantUiTests.cs`: the check box is hidden while `CanIncludeSampleRows` is false and toggles `IncludeSampleRows`; with a non-empty `Diff` the panel holds two `DdlPane`s whose `Lines` are the diff.
- [x] Implement.
- [x] Drive (recipe 3) against the fake server, as P22-06; captures dark / French and light / English.
- [x] Docs: README assistant section (sample rows choice, fix diff), ADR 0019 line updated (the heads offer the choice), `CHANGELOG.md` line under unreleased.
- [x] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- Recipe 2 and 3 acceptance; docs updated.

## Risks
- None beyond P22-06.

## Suggested commit message
Show the AI fix diff and the sample rows choice in the Avalonia assistant panel

## Done notes
- `AssistantPanel` (Avalonia): two linked `DdlPane`s created lazily on the first non-empty `Diff` (height capped at 12 rows) above the reply; `Include sample rows (5)` check box beside the action buttons, visible while `CanIncludeSampleRows`, tooltip from `assistant.sampleRowsTip`. UiText keys already added by P22-06. Tests in `AssistantUiTests` (check box hidden or shown and toggling `IncludeSampleRows`; two panes holding `vm.Diff`, hidden after `Clear`). Docs: README, ADR 0019, `docs/release.md` privacy paragraph, `CHANGELOG.md`.
- Verified: build -warnaserror `Squill.slnx` 0 warnings, all tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only. Driven on the freshly published exe against a fake OpenAI-compatible `HttpListener` (outside the repo, test key `test-key` stored through Settings): Fix shows both panes and `Apply fix` (dark English, light French); on `local-sqlite` with `Allow sample rows` on, the ticked check box added the sample rows to the sent request (fake server log: exactly one of two requests). The preview window is a real window here, so it was readable through `Focus-Dialog` and a capture.
- Not driven: `Apply fix` click, scroll of a diff over 12 rows, preview text scrolled down to the `Sample rows` section (checked through the request log instead). The check box appears only after the panel is reopened once a result exists (`CanIncludeSampleRows` is computed on `RefreshAsync`); the diff marks the failed statement `+` and the fix `-` as in WinUI (P22-06), which reads reversed.
