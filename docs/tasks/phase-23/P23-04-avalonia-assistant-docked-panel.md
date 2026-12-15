# P23-04 - Avalonia: the assistant as a right-docked panel (Yaapic layout)

Status: done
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
- [x] Tests first in `AssistantUiTests.cs` (headless): with the feature off the panel shows only the reason and `Set up...`; after a fake reply the conversation holds a right-aligned user bubble and an assistant entry with a SQL block and its three buttons; a pending entry shows a progress ring; `Stop` gives the `Stopped` line; the token line shows `StatusText`; the sample rows chip is hidden while `CanIncludeSampleRows` is false and toggles `IncludeSampleRows`; the fix proposal card holds the two `DdlPane`s and `Apply fix`; `Ctrl+Enter` in the input calls `PrepareAsync` with Generate and `Enter` alone adds a new line; the toolbar icon is visible while the feature is off. Update the P22-07 tests that looked for the check box.
- [x] Implement.
- [x] Recipe 3 drive on the published Avalonia exe against the fake server, the same steps as P23-02; captures dark English and light French; compare with the WinUI captures of P23-02 and Yaapic's PNGs; differences in the Done notes.
- [x] Recipe 2 and 3 acceptance (Avalonia).

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive steps seen or `not driven (<why>)`.

## Risks
- `GridSplitter` with a column hidden by a binding: hide both the splitter and the column width (set to 0) rather than only the panel, or the splitter stays draggable.

## Open points (defaults)
- None beyond the phase open questions.

## Suggested commit message
Dock the Avalonia AI assistant on the right with a conversation, chips and a sparkle toggle

## Done notes
- Implemented: `AssistantPanel` rebuilt as the right column (header with provider line and three icon buttons, not-ready state with `Set up...`, conversation built in code from `Entries`, chips row, multi-line input with `Send` / `Stop`, token line, proposal card with the two `DdlPane`s and `Apply fix`); `QueryTabView.axaml` wraps editor, splitter and results in `Work` and docks panel and a 5 px `GridSplitter` in `Dock` (`*,0,0` columns, both collapse to 0 while closed, column capped to min(640, dock width - 300), drag-completed writes `AssistantPanelState.Width`); sparkle toolbar button (`SquillIconSparkle`, visible while the tab has an assistant, active background while open, tooltip with the live gesture); `Fix with AI` under a failed message result; `assistant.toggle` in `MainWindow.RegisterKeys`; `RefreshAsync` still runs on `Attach` and when the settings window closes.
- Ctrl+Enter: the window-level `query.run` binding fired before the input's handler (the query was re-run), so `query.run` / `query.runAlt` now step aside while `AssistantPanel.OwnsFocus(focused)` is true; the input handles Ctrl or Meta + Enter on the tunnel. Enter alone is a new line (driven).
- Deviations: Avalonia has no progress ring, a 64 x 3 indeterminate `ProgressBar` (accessible name `assistant.working`) marks the pending entry; the chips row is a `WrapPanel` (the French labels overflowed a 380 px grid row); the `mono` class does not style `SelectableTextBlock`, the SQL box sets the mono font through the resource instead; the Fix with AI / panel code keeps `AssistantPreviewWindow` until P23-05.
- Tests: `AssistantUiTests` rewritten (feature off, reply with right-aligned bubble and three buttons, pending bar and `Stopped`, sample rows chip, proposal card, Ctrl+Enter / Enter, sparkle visible while off and dock column follows open, Fix with AI on a failed statement); Avalonia 273, Presentation 2236, WinUI 245, 0 failures; one scanner entry (`SQL`) in `ignored-literals.txt`.
- Drive (published exe, local fake `HttpListener`): dark English then light French. Seen: panel off (reason, `Set up...`, sparkle visible, no request in the log), `Ctrl+Shift+I` toggles, ready panel (provider line, schema chip, sample rows chip with a grid result), multi-line input, `Ctrl+Enter` opens the preview and does not run the query, `Send` sends one request, user bubble right, SQL block with `Insert` / `Replace selection` / `Copy`, token line, pending bar then `Stop` gives `Stopped`, HTTP 500 gives the red system line, `Fix with AI` on `select * from missing` gives the proposal card, `Apply fix` replaces the statement, drag of the splitter clamps at the maximum, French wrapping of the chips. Not driven: drag below 300 px, the width on a second tab (covered by the shared `AssistantPanelState`, not by the drive), Production chip, `Replace` / `Copy` / `Explain` buttons, panel off in light English, Ctrl+Z after `Apply fix`.
- Differences from WinUI / Yaapic: no ring (bar), no streaming, quick actions wrap with the chips instead of sitting right-aligned, the proposal card shows the two diff panes and `Apply fix` (`Review...` comes with P23-05). The diff marks are reversed here as in P22-07 and P23-02: the failed statement is on the left with `+` in green, the fix on the right with `-` in red; P23-05 must fix the direction (swap the `sourceSide` of the two panes or the `Align` argument order) and add a test.
- Verified: `Squill.slnx` and `Squill.Windows.slnx` build with -warnaserror, 0 warnings; `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only (6).
