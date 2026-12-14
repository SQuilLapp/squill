# P23-02 - WinUI: the assistant as a right-docked panel (Yaapic layout)

Status: todo
Depends on: P23-01

## Goal
Redraw the WinUI assistant panel the way Yaapic's assistant looks (`D:\yaapic\docs\screenshots\m9-ai\panel-off-*.png`, `answer-*.png`, `streaming-*.png`, `rate-limit-*.png`; layout in `D:\yaapic\src\Yaapic.App.WinUI\Views\AssistantPanelView.xaml`, read-only): a panel docked on the right of the query tab with a header, a not-ready state with `Set up...`, a conversation with message bubbles, context chips, a multi-line input with `Send` / `Stop`, and a token status line; a sparkle icon button and `Ctrl+Shift+I` to toggle it; `Fix with AI` on a failed statement's message. Same behaviour as today: the preview dialog still comes before any send.

Exists today (checked in the code):
- `src/Squill.App.WinUI/Views/AssistantPanel.cs` (code-built `UserControl`, placed in `QueryTabView` in `var below = new StackPanel { Children = { _conflict, _parameters, _assistant } }` under the editor, line ~161), static `OpenSettings` hook set in `MainWindow.xaml.cs` line 90; `AssistantPreviewDialog.cs`.
- `src/Squill.App.WinUI/Views/QueryTabView.cs`: `_assistantButton` (text `AI`, `GhostButtonStyle`, hidden while the feature is off, hidden at compact toolbar level 7, lines ~35, 588-597, 700-730), `Attach` on tab change (line ~848), message results drawn around line 1057 (`isText`).
- `src/Squill.App.WinUI/Controls/Splitter.cs` (`new Splitter(vertical)`, `ResizeBefore`), `Tokens.Brush(this, key)`, `Icons.Create(key, size, brush)`, `Styles/Icons.xaml` (24 x 24 line icons, no sparkle), `Styles/Controls.xaml` (`PrimaryButtonStyle`, `GhostButtonStyle`, `IconButtonStyle`, `MonoTextBlockStyle`), accelerators through `AcceleratorSet` / `_accelerators.Add(id, action)` in `MainWindow.xaml.cs`.
- Source-scan tests: `tests/Squill.App.WinUI.Tests/AssistantPanelTests.cs`.

## Design decisions (final)
Theme mapping and texts: phase 23 section of `docs/tasks/README.md`. Reimplemented, not copied: Yaapic's XAML is a layout reference only (MIT, see the phase section); SQuilL keeps its code-built controls, tokens and icons.

- **Icon.** New `SquillIconSparkle` in `Styles/Icons.xaml`, drawn for SQuilL on the 24 x 24 grid (stroke 1.5 like the others): `M12,3 L13.6,10.4 L21,12 L13.6,13.6 L12,21 L10.4,13.6 L3,12 L10.4,10.4 Z M19,2.5 V6.5 M17,4.5 H21`. Not Yaapic's FluentIcons `Sparkle`.
- **Toolbar button.** `_assistantButton` becomes a 28 x 28 `IconButtonStyle` button with the sparkle (16), tooltip `assistant.toggleTip` with the live gesture of `assistant.toggle` (same refresh as the other hints, `KeymapInput.Changed`), accessible name `assistant.title`. Visible whenever the tab has an assistant, also while the feature is off (the panel then explains how to set it up, as Yaapic); background `SquillBgActiveBrush` while the panel is open. It stays in the toolbar's compact rule (an icon is narrower than the old text button; check the P22-04 overlap at 960 px).
- **Dock.** In `QueryTabView`, everything below the toolbar goes into a grid `[* | 5 px splitter | panel width]`; the panel spans editor and results; column and splitter collapse while `IsOpen` is false. The splitter drag writes `AssistantPanelState.Width` (clamped by P23-01); the column follows that width. The panel leaves the `below` stack. Left border 1 px `SquillBorderBrush`, background `SquillBgSurfaceBrush`.
- **Header** (40 px, bottom border `SquillBorderSubtleBrush`, padding 14,0,8,0): title `assistant.title` SemiBold `SquillFgBrush`; `ProviderText` 12 px `SquillFg2Brush`, trimmed, hidden when not ready; three `IconButtonStyle` buttons with tooltips and accessible names: `SquillIconPlus` = `Clear()` (`assistant.newConversation`), `SquillIconSettings` = open the settings (`assistant.settings`), `SquillIconClose` = close. The header busy ring is removed (the pending entry shows it).
- **Not ready** (`!IsReady`): only the reason text (`DisabledReason`, wrap, `SquillFg2Brush`, padding 14,16) and a `PrimaryButtonStyle` button `assistant.setUp` that opens the settings. The `Settings...` hyperlink goes.
- **Conversation** (`ScrollViewer`, a `StackPanel` with spacing 10 and margin 12,8, rebuilt in code from `Entries` on `CollectionChanged` and on `Paint`; never `ItemsSource`): user entry = `Border` aligned right, `SquillBgRaisedBrush`, corner 6, padding 10,8, max width 85 % of the panel, selectable wrapped text; assistant entry = full width, no fill: prose as selectable `TextBlock`s (`SquillFgBrush`), SQL blocks as a header row (`SQL` in 12 px `SquillFg2Brush`, then `GhostButtonStyle` buttons `assistant.insert`, `assistant.replace`, `assistant.copy`) over the mono text in a `Border` (`SquillBgBaseBrush`, border `SquillBorderSubtleBrush`, corner 6, padding 10,8, max height 360 then scroll); the block equal to `FixProposal` is a proposal card instead: `Border` `SquillBgRaisedBrush`, 1 px `SquillAccentBrush`, corner 6, padding 10,8, title `assistant.proposedFix` SemiBold, the SQL, then the existing two linked `DdlPane`s (moved here from the panel top, capped at 12 rows) and `assistant.apply` (`PrimaryButtonStyle`); P23-03 replaces panes and button by `Review...`. System entry = 12 px italic `SquillFg2Brush`, `SquillDangerBrush` when `IsError`. Pending entry = a 16 px `ProgressRing` with accessible name `assistant.working`. Each entry's accessible name is its text. Scrolls to the newest entry when one is added unless the user scrolled up.
- **Chips and quick actions** (one row, padding 12,4): schema chip (`Border` corner 12, `SquillBgRaisedBrush`, 1 px `SquillBorderBrush`, padding 10,2, 12 px text `ContextChipText`; on Production `SquillEnvProdSoftBrush` / `SquillEnvProdBrush` and `assistant.chip.production`); sample rows toggle chip (same shape, `SquillIconCheck` 12 when on, toggles `IncludeSampleRows`, tooltip `assistant.sampleRowsTip`, visible while `CanIncludeSampleRows`; replaces the check box); right-aligned `GhostButtonStyle` buttons `assistant.explain` (visible when ready) and `assistant.fix` (visible when `CanFix`).
- **Input** (padding 12,4, grid `[* | auto]`): `TextBox` with `AcceptsReturn`, wrap, min height 64, max height 140, placeholder `assistant.promptHint`, accessible name `assistant.input`; `Ctrl+Enter` builds the Generate preview (`Enter` is a new line; check that the Global `connections.test` and the Editor `query.run` gestures do not take it while the input has focus); `Escape` closes the panel (kept). `Send` (`PrimaryButtonStyle`, `assistant.send`, bottom aligned) swaps with `Stop` (`editor.stop`) while `IsBusy`. The preparation `Error` shows above the input in `SquillDangerBrush`.
- **Status line**: `StatusText`, 12 px `SquillFg2Brush`, margin 12,0,12,8, collapsed when empty.
- **Fix with AI**: on the message result whose `IsFailure` is true, a `GhostButtonStyle` button `assistant.fixWithAi` next to the message text, visible while the tab's assistant `IsReady`; it calls `BeginAsync(AssistantAction.Fix)`.
- **Shortcut**: `_accelerators.Add("assistant.toggle", ...)` in `MainWindow.xaml.cs` calling `WorkspaceViewModel.ToggleAssistantCommand`.
- **Settings**: header gear and `Set up...` call the existing `OpenSettings` hook; P23-03 makes it open the AI page.
- WinUI AOT rules (recipe 3): no `ItemsSource`, no `Application.Current.Resources[...]` brush lookup (styles and the mono font from the application resources are fine, as today), `Paint()` repaints every code-built element on a theme change.

## Out of scope
- The preview dialog, the fix review dialog and the settings page (P23-03). Avalonia (P23-04).

## Tasks
- [ ] Tests first in `AssistantPanelTests.cs` (source scan, as the existing ones): no `ItemsSource` and no `Brush"]` (kept); the panel reads `Entries`, `ProviderText`, `StatusText`, `ContextChipText`, `FixProposal`, `CanFix`, `IsReady`; `assistant.setUp`, `assistant.newConversation`, `assistant.working`, `assistant.chip.sampleRows` used; `AcceptsReturn = true` and a `Control` + `Enter` check on the input; the two `DdlPane`s still created lazily (now under the proposal card); `QueryTabView` builds a `Splitter` for the assistant column and writes `AssistantPanelState.Width`; `SquillIconSparkle` exists in `Icons.xaml`. Update the sample rows test to the chip.
- [ ] Implement. Keep `assistant.button`, `assistant.settingsLink` and `assistant.sampleRows` in the catalogs (the Avalonia head still reads them); P23-05 removes them.
- [ ] Recipe 3 drive on the published WinUI exe against a local fake OpenAI-compatible `HttpListener` (outside the repo, as P21-95; never a real key): panel off (default settings: off text and `Set up...` only, toolbar icon visible, no request in the fake server log), panel ready (provider line, chips), a Generate request (user bubble right, pending ring, reply with a SQL block and its buttons, token line), `Stop` during a slow reply (`Stopped`), an error reply (red system line), Fix from `Fix with AI` on a failed `SELECT * FROM missing` (proposal card), `Ctrl+Shift+I` toggles, the width is kept when switching tabs and clamped at 300 / 640, Production chip on a Production profile. Dark French and light English captures; compare each with the matching Yaapic PNG (`panel-off`, `answer`, `streaming`, `stopped`, `rate-limit`) and write the differences that remain in the Done notes.
- [ ] Recipe 2 and 3 acceptance (WinUI).

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline warnings only, the drive above with every step either seen or written `not driven (<why>)`.

## Risks
- The right column narrows the editor and the results grid: check the toolbar compact levels and the result header (P21-116) with the panel open at 1280 px.
- `Ctrl+Enter` is `query.run` in the editor: the input must handle it before any window-level accelerator.

## Open points (defaults)
- The panel starts below the query toolbar, not beside the tab strip as in Yaapic (the toolbar keeps the toggle in place).

## Suggested commit message
Dock the WinUI AI assistant on the right with a conversation, chips and a sparkle toggle
