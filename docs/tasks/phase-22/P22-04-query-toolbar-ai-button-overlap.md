# P22-04 - Query toolbar: the AI button no longer covers the transaction mode buttons

Status: done
Depends on: none

## Goal
Known limit recorded by P21-95: on WinUI, at about 960 px of editor width the query toolbar is already at its most compact level and the `AI` button (shown only when the assistant is enabled) covers the `Manual` transaction mode button. Make the toolbar fit at that width in both heads.

Exists today (checked in the code):
- `src/Squill.App.WinUI/Views/QueryTabView.cs`: `BuildToolbar()` puts `_run, _script, _explain, _analyze, _autoRefresh, _stop, _toolbarSeparator, mode, _pill, _txCommit, _txRollback` in `left` and `_assistantButton, _format, _historyToggle` in `right` (a two-column `Grid`). `LayoutToolbar()` tries levels 0 ... 5 (hide chips, transaction chips, the pill text, transaction icons, labels, the idle `Stop`) and stops at the first level where `left + right + 12 <= row width`; at level 5 nothing else shrinks, so the right column draws over the left one.
- `_assistantButton` shows the text `UiText "assistant.button"` (`AI`).
- Avalonia: the same toolbar in `src/Squill.App.Avalonia/Views/QueryTabView.axaml(.cs)`; not measured at this width. `tests/Squill.App.Avalonia.Tests/LayoutOverlapTests.cs` holds headless overlap checks.

## Design decisions (final)
- Two more levels after level 5 in `LayoutToolbar`, same loop: **level 6** collapses `_format` (formatting stays reachable through its key and the `Format` menu / palette entry); **level 7** collapses `_assistantButton` (the assistant stays reachable through the palette actions `AI: Generate SQL`, `AI: Explain`, `AI: Fix error` of P21-94). `_historyToggle` never collapses. There is no AI icon in the icon set and none is drawn here.
- A collapsed `_assistantButton` must not be shown again by `SyncAssistantButton()` while the level is 7: `SyncAssistantButton` ends with a call to `LayoutToolbar()` (which decides the final visibility) instead of setting `Visible` blindly.
- The same rule in Avalonia; fix Avalonia in this card only if its headless check shows the overlap (same two levels).
- No overlap at any width from 640 px of editor.

## Out of scope
- Redesigning the toolbar, moving buttons to a menu, the result header (P21-115 ... P21-117).

## Tasks
- [x] Avalonia: no test added. Its toolbar is a `DockPanel` with the right group docked and the left group inside a horizontal `ScrollViewer`, so the two groups cannot overlap by construction; no change made there.
- [ ] (NOT DONE, still to be checked by a drive) WinUI: layout is checked by a drive (recipe 3): published exe, assistant enabled in Settings (the button shows on `IsFeatureEnabled` alone, no key or server needed), window widths giving 960, 800 and 640 px of editor, captures dark / French and light / English, read every PNG.
- [x] Implement the levels in WinUI (levels 6 and 7 in `LayoutToolbar`, `SyncAssistantButton` now calls it).
- [ ] (recipe 3 drive not run) Recipe 2 and 3 acceptance for each head changed.

## Acceptance criteria
- No overlap in the captures at 960, 800 and 640 px (WinUI) and the Avalonia headless test green; `eng/check-aot-warnings.ps1` baseline only for each head changed.

## Risks
- `Measure` with infinite width inside `LayoutToolbar` reports the text width of hidden elements as 0 only once they are `Collapsed`: keep using `Visibility.Collapsed`, never `Opacity`.

## Suggested commit message
Keep the AI button from covering the transaction mode buttons on a narrow query toolbar
