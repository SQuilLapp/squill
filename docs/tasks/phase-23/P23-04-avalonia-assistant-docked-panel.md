# P23-04 - Avalonia: the assistant as a right-docked panel (Yaapic layout)

Status: todo
Depends on: P23-01, P23-02

## Goal
The Avalonia twin of P23-02: the same right-docked panel, header, not-ready state, conversation bubbles, chips, multi-line input with `Send` / `Stop`, status line, sparkle toggle, `Ctrl+Shift+I` and `Fix with AI`. Yaapic has no Avalonia assistant (its M9-86 / M9-87 are still `todo`), so the reference is SQuilL's WinUI panel after P23-02 plus Yaapic's WinUI screenshots.

Exists today (checked in the code):
- `src/Squill.App.Avalonia/Views/AssistantPanel.cs` (code-built `Border`, a row under the editor in `QueryTabView.axaml`), `AssistantPreviewWindow.cs`; `QueryTabView.axaml(.cs)` (AI toolbar button, attach per tab); `MainWindow.axaml.cs` (`keys.Add(id, action)` at line ~69, `Head(...)` palette entries at line ~224); `Styles/Icons.axaml` (`StreamGeometry` line icons, `Path.icon` class), button classes `primary`, `ghost`; resources bound with `this.GetResourceObservable("SquillBgSurfaceBrush")`; `Controls/DdlPane.cs`.
- Headless tests: `tests/Squill.App.Avalonia.Tests/AssistantUiTests.cs` (P21-96, P22-07).

## Design decisions (final)
- Same structure, sizes, tokens, texts and rules as P23-02 (read its Design decisions); Avalonia specifics only:
  - `SquillIconSparkle` added to `Styles/Icons.axaml` with the same path data as WinUI.
  - Dock: in `QueryTabView.axaml`, a column `[* | GridSplitter 5 | panel]` right of editor and results; the splitter's drag-completed writes `AssistantPanelState.Width`, the column width follows it; column and splitter hidden while closed.
  - Conversation, chips and quick actions built in code from `Entries` (the head already builds the panel in code; keep it so the headless tests can read the controls).
  - `Ctrl+Shift+I` through `keys.Add("assistant.toggle", ...)` in `MainWindow.axaml.cs` (macOS `Cmd` follows the keymap's existing platform mapping, nothing special here).
  - Input: `TextBox` with `AcceptsReturn = true`, `TextWrapping = Wrap`, min height 64, max height 140; `Ctrl+Enter` handled in `KeyDown` with `KeyModifiers.Control` (and `Meta` on macOS if the keymap maps it).
  - Popups are invisible to the capture tools (recipe 3): chips and the toolbar tooltip are checked through the view-model in the headless tests.

## Out of scope
- Preview window, fix review window and settings page (P23-05). WinUI.

## Tasks
- [ ] Tests first in `AssistantUiTests.cs` (headless): with the feature off the panel shows only the reason and `Set up...`; after a fake reply the conversation holds a right-aligned user bubble and an assistant entry with a SQL block and its three buttons; a pending entry shows a progress ring; `Stop` gives the `Stopped` line; the token line shows `StatusText`; the sample rows chip is hidden while `CanIncludeSampleRows` is false and toggles `IncludeSampleRows`; the fix proposal card holds the two `DdlPane`s and `Apply fix`; `Ctrl+Enter` in the input calls `PrepareAsync` with Generate and `Enter` alone adds a new line; the toolbar icon is visible while the feature is off. Update the P22-07 tests that looked for the check box.
- [ ] Implement.
- [ ] Recipe 3 drive on the published Avalonia exe against the fake server, the same steps as P23-02; captures dark English and light French; compare with the WinUI captures of P23-02 and Yaapic's PNGs; differences in the Done notes.
- [ ] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive steps seen or `not driven (<why>)`.

## Risks
- `GridSplitter` with a column hidden by a binding: hide both the splitter and the column width (set to 0) rather than only the panel, or the splitter stays draggable.

## Open points (defaults)
- None beyond the phase open questions.

## Suggested commit message
Dock the Avalonia AI assistant on the right with a conversation, chips and a sparkle toggle
