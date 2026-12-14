# P22-06 - AI assistant: sample rows tick and fix diff rows (WinUI)

Status: done
Depends on: P22-05

## Goal
Two gaps of the WinUI assistant panel recorded by P21-95: the fix diff rows (`AssistantViewModel.Diff`) are not drawn (only the `Apply fix` button is), and the per-request sample rows choice of P22-05 has no control.

Exists today (checked in the code):
- `src/Squill.App.WinUI/Views/AssistantPanel.cs` (code-built panel under the editor, attached in `QueryTabView.cs`), `AssistantPreviewDialog.cs`.
- `AssistantViewModel.Diff` is an `IReadOnlyList<AlignedLine>` (`src/Squill.Presentation/Compare/LineDiff.cs`), set after a `Fix` reply, empty otherwise.
- `src/Squill.App.WinUI/Controls/DdlPane.cs`: draws `AlignedLine`s (line numbers, `+` / `-` marks, tinted rows, hatched fillers) for the schema compare view; constructor `DdlPane(bool sourceSide)`, property `Lines`, two panes share scrolling through `Scrolled` / `Follow`.
- P22-05 adds `IncludeSampleRows` and `CanIncludeSampleRows`.

## Design decisions (final)
- **Diff**: when `Diff` is not empty, the panel shows two `DdlPane`s side by side (left = failed statement, `sourceSide: true`; right = proposed fix) above the `Apply fix` button, with linked scrolling like the compare view, height capped at 12 rows (scroll inside). Hidden when `Diff` is empty.
- **Sample rows**: a `CheckBox` `Include sample rows (5)` next to the action buttons, two-way bound to `IncludeSampleRows`, visible only while `CanIncludeSampleRows`; tooltip says the rows are shown in the preview before anything is sent.
- New UiText keys `assistant.sampleRows` and `assistant.sampleRowsTip` in both catalogs.
- No `ItemsSource` on code-built controls, no `Application.Current.Resources[...]` brush lookup (recipe 3).

## Out of scope
- Avalonia (P22-07), any change to `DdlPane` beyond what reuse needs (if it needs a public change, keep it minimal and note it).

## Tasks
- [x] Tests first: text-check tests in `tests/Squill.App.WinUI.Tests` (link `AssistantPanel.cs` as `Content` like the other views): the panel builds `DdlPane` from `Diff` and a `CheckBox` bound to `IncludeSampleRows`; catalog parity and used-keys tests for the two keys.
- [x] Implement.
- [x] Drive (recipe 3) against a local fake OpenAI-compatible server (`HttpListener`, kept out of the repo, as P21-95): run a failing statement, `Fix`, see the two panes and `Apply fix`; with `Allow sample rows` on, run a select, tick, see the rows in the preview, `Send`; captures dark / English and light / French, read every PNG. Never a real paid key.
- [x] Recipe 2 and 3 acceptance (WinUI, `Squill.Windows.slnx`).

## Acceptance criteria
- Recipe 2 and 3 acceptance; the preview shows the sample rows only after the tick; the diff panes show the failed and the fixed statement.

## Risks
- Create the two `DdlPane`s only when `Diff` is first non-empty (lazy), not per tab at startup.

## Suggested commit message
Show the AI fix diff and the sample rows choice in the WinUI assistant panel

## Done notes
- `AssistantPanel`: two `DdlPane`s (created lazily on the first non-empty `Diff`, scroll linked, height capped at 12 rows) above the reply; `Include sample rows (5)` check box beside the action buttons, shown while `CanIncludeSampleRows`. UiText `assistant.sampleRows` / `assistant.sampleRowsTip` in both catalogs. Tests: `AssistantPanelTests` (text checks, `AssistantPanel.cs` linked as Content).
- Verified: build -warnaserror `Squill.slnx` and `Squill.Windows.slnx`, all tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline only. Driven on the published exe with a fake OpenAI-compatible `HttpListener` (outside the repo): Fix on a failing statement shows both panes and `Apply fix` (dark English, light French, read); on a Local connection with `Allow sample rows` on, the ticked check box adds the `Sample rows` section to the preview and the sent request (the fake server log has it in exactly one of two requests).
- Not driven: `Apply fix` click, scrolling of a diff longer than 12 rows, unticked check box captures in light / French. At a narrow window the prompt box shrinks and the `Fix error` button is clipped on the right (pre-existing layout, worse by the check box width).
