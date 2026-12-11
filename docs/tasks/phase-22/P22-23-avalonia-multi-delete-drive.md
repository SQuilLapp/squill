# P22-23 - Avalonia: drive the multi-delete checklist

Status: partial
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
- [x] Publish, drive, fill `Result`, Done notes.
- [x] Update "Left open by phase 20" item 3 in the task index.
- [x] Close the app; `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Every Avalonia row of `multi-delete.md` has an `agent:` result; any code fix passes recipe 2 and 3 acceptance.

## Risks
- None beyond P22-22.

## Suggested commit message
Drive the Avalonia multi-table delete left open by phase 20

## Done notes
Published AOT Avalonia exe, SQLite scenario (`New-VisualProfile.ps1 -Scenario Full` plus `m_a`, `m_b`, `m_c`), driven with `-X -Y` (logical = screen px / 1.5) and `-Modifiers`; dark / French first, then light / English on a Production profile. Click, Ctrl+click and Shift+click select rows (the P20-08 failure does not reproduce); Delete, the confirmation, cancel, the refusal, two connections, the production dialog (wrong name keeps Apply disabled, unlike WinUI; Enter cancels) all behave as described; results are in `docs/verification/multi-delete.md`. Checks of the WinUI notes: view in the selection: Delete opens nothing (menu popup not captured); History stays empty after a cancelled delete (a real drop was not checked there); the status bar problem reproduces (P22-28); "Masquer la table" not checked (popup); the production Apply is not enabled with a wrong name on Avalonia. Bugs found: P22-27 (drop under a view: refresh error shown as failed drop, explorer stale), P22-28 (status bar name, stale Properties). Not driven: rows 11, 12, 17 (popup menu, Manual mode, designer tab), 13-15 (engines), the menu texts (popup). No code changed, so no build was needed. Status `partial` because those rows were not run. Captures not committed.
