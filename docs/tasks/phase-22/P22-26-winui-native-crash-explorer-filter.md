# P22-26 - WinUI: intermittent native crash in the explorer with a filter active

Status: todo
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
