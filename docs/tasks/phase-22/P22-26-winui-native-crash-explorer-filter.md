# P22-26 - WinUI: intermittent native crash in the explorer with a filter active

Status: todo (investigated 2026-12-11, not reproduced after P22-27/P22-28; no fix made)
Depends on: P22-22

## Goal
The published WinUI head crashed three times during P22-22 (Windows Application Error 0xc0000005 in `Microsoft.UI.Xaml.Controls.dll`, fault offsets 0x20351a and 0x283352), always with the explorer filter `m_` active after a refresh: Delete on a table multi-selection; expanding the connection chevron; the second Ctrl+click after a `delete` in Manual mode. Not reproduced in several other attempts; no crash.log was written.

## Design decisions (final)
- First find a reliable repro (filter active, tree rebuilt by refresh or drop, then select/expand), then fix the tree item/selection handling; add a test where the shared logic allows.

## Out of scope
- Other crashes (see P22-02).

## Tasks
- [ ] Reproduce, root-cause, fix; drive again on the published exe.
- [ ] Build `-warnaserror`, tests, Native AOT publish.

## Suggested commit message
Fix the WinUI explorer crash when the tree changes under an active filter

## Investigation notes (2026-12-11)
Fresh Native AOT publish of `de4f51b` (after P22-27 and P22-28), throwaway SQLite data (12 `m_*` and 12 `x_*` tables), filter `m_`, driven with `Drive-Window.ps1` (mouse, `-Modifiers Ctrl|Shift`).
- Crashed once: Application Error 0xc0000005 in `Microsoft.UI.Xaml.Controls.dll`, fault offset `0x20351a` (same as the P22-22 crash), no `crash.log` written. It happened inside a batch of about 8 deletes (filter active, Ctrl+click multi-selection, Delete + OK) followed by one loop of: click connection, click `m_t9`, Ctrl+click `m_t10`, Shift+click `m_t11`, double-click connection. Two of those steps (Refresh, Collapse all buttons, clicked by `-Name` although they only have an `Id`) silently did nothing, so the exact sequence is not known. The desktop was shared with another WinUI app that stole focus and typed into the filter box during the run, so a stray input may have been part of it.
- Not reproduced afterwards: the same selection sequence (click, Ctrl+click, Shift+click) plus Refresh, Collapse all and re-expand with the filter active, 6 loops; then 4 loops of create tables, Refresh, select 2, Delete + OK, click connection, select 2 more, double-click connection. No crash.
- Not isolated; no code change. Suspect (unproven): stale entries in `Tree.SelectedItems` for nodes hidden (`Visibility=Collapsed` through `IsVisible`) or removed by `Reload`, then `SetSelection` clearing them.
- Not done: the Manual-mode `delete` then Ctrl+click path, the chevron expand with a filter after a refresh, Native AOT test run for a fix (there is none). Next step: a repro needs a quiet desktop (no other app taking focus) and `crash.log` plus a dump (`WER LocalDumps`) to get the managed/native stack.
