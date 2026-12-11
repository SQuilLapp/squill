# P22-23 - Avalonia: drive the multi-delete checklist

Status: todo
Depends on: P22-21, P22-22

## Goal
"Left open by phase 20" item 3: the Avalonia explorer multi-select was never driven in the published exe (P20-08: the driver's click did not select a row and it had no modifier click), only headless tests. Drive it now with the P22-21 modifier click.

Exists today:
- `docs/verification/multi-delete.md` (Avalonia rows), [phase 20 verification recipe](../phase-20/verification-recipe.md) (agents write `agent: ...` in `Result`, never tick).
- Avalonia popups (context menus, the confirmation if it is a popup) are invisible to the capture tools (P20-19): check their state through the view-model test or say `not captured (popup)` while still driving the keys.

## Design decisions (final)
- Same scenario and rules as P22-22, published Avalonia exe: click, Ctrl+click, Shift+click, the menu entry, `Delete`, the confirmation, cancel, the refusal when a table outside the selection references one, Production and `Manual` mode rows; dark / French and light / English captures.
- If a plain or modifier click still does not select a row, find out why (focus, hit testing of the tree item) and record it; a fix in Avalonia code is in scope only if small (with a headless test), otherwise card it as `P22-24` onwards.

## Out of scope
- WinUI, engines other than SQLite.

## Tasks
- [ ] Publish, drive, fill `Result`, Done notes.
- [ ] Update "Left open by phase 20" item 3 in the task index.
- [ ] Close the app; `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Every Avalonia row of `multi-delete.md` has an `agent:` result; any code fix passes recipe 2 and 3 acceptance.

## Risks
- None beyond P22-22.

## Suggested commit message
Drive the Avalonia multi-table delete left open by phase 20
