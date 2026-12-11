# P22-21 - Tooling: file picker windows and modifier clicks in Drive-Window.ps1

Status: done
Depends on: none

## Goal
Tooling wish of "Left open by phase 20" item 14, the reason several drives stayed partial: `tools/visual/Drive-Window.ps1` cannot reach the native file picker of the WinUI head (P20-10: M10 import past step 1; P20-11: the save dialog) and has no modifier click (P20-07, P20-08: Ctrl+click multi-select in the explorer). Add both.

Exists today (checked in the code):
- `tools/visual/Drive-Window.ps1` (P20-01): `-Action Dump|Click|Key|Type|Wait|Hover|Focus-Dialog|SelfTest`, `-Process`, `-Name`, `-ControlType`, `-Index`, `-Mode Invoke|Mouse|DoubleClick|RightClick`, `-Keys`, `-Text`, `-X` / `-Y`; keys only after the foreground check (`GetForegroundWindow`, exit 2 when the target is not in front); `SqDrv.TopLevel(pid)` lists the visible top-level windows of **one** process.
- P20-11 Done notes: the WinUI save / open dialog belongs to a separate process `PickerHost` (`Focus-Dialog` finds no secondary window of the app, and the foreground rule refuses keys); it was driven once with a one-off mouse click and `SendKeys`.
- `tools/visual/README.md` documents the driver; `-Action SelfTest` checks it.

## Design decisions (final)
- New switch `-Picker`: the target window is the visible top-level window of a `PickerHost` process **whose owner window belongs to `-Process`** (`GetWindow(h, GW_OWNER)` walking up to a window of that process); if none within `-TimeoutSeconds`, exit 1. Every action (`Dump`, `Click`, `Type`, `Key`) then works on that window with the same foreground rule (the picker window must be in front). Typing a path into the file name box and `Enter` is the supported way to choose a file.
- New parameter `-Modifiers` (`Ctrl`, `Shift`, `Alt`, combinable as `Ctrl+Shift`) for `Click` with `-Mode Mouse` (and `-X` / `-Y` clicks): the modifier keys are held down with `SendInput` around the mouse click and always released in a `finally`.
- `SelfTest` adds a check that the modifier keys are released after a click (`GetAsyncKeyState`); the picker mode is proved by driving the WinUI head (task below), not by the self-test.

## Out of scope
- Driving any checklist (P22-22, P22-23), names for unnamed controls (a separate wish).

## Tasks
- [x] Implement both; update `tools/visual/README.md` (examples for `-Picker` and `-Modifiers`).
- [x] Prove: publish the WinUI head, open `Open script...` (File menu), choose a `.sql` file with `-Picker` `Type` + `Key Enter`, the script tab opens; Ctrl+click two tables in the WinUI explorer with `-Modifiers Ctrl`, the menu shows `Supprimer 2 tables` (French) - cancel, nothing dropped. Captures read; not committed.
- [x] `-Action SelfTest` green.
- [x] Close the app; no product code, so no build of the solution is needed beyond the publish used for the proof.

## Acceptance criteria
- Both proofs recorded in the Done notes with the commands used; `SelfTest` exit 0; modifier keys never left down (checked after a forced error in the click).

## Risks
- A stuck modifier key would type into other programs: the `finally` release is mandatory and tested.

## Suggested commit message
Drive file picker windows and modifier clicks with Drive-Window.ps1

## Done notes
- `Drive-Window.ps1`: `-Picker` (PickerHost window whose owner chain reaches `-Process`, polled for `-TimeoutSeconds`, exit 1 otherwise) and `-Modifiers` (held with `SendInput` around the mouse click, released in a `finally`); README updated. `SelfTest` now also clicks with `Ctrl+Shift` and, after a forced error inside the held block, checks with `GetAsyncKeyState` that Ctrl, Shift and Alt are up: `selftest ok`, exit 0.
- Proof on the published WinUI head (`dotnet publish src/Squill.App.WinUI -c Release -r win-x64`, `SQUILL_LANGUAGE=fr`, profile of `New-VisualProfile.ps1`): connected `pg-prod-eu`; File menu, `Hover` then `Click -Name "Ouvrir un script..." -ControlType MenuItem -Mode Mouse` (the Open script command needs a connection; `Invoke` on the menu item threw "Erreur non reconnue" and a mouse click without a prior `Hover` did nothing); `Dump -Picker` listed the `Ouvrir` dialog; `Type -Picker -Text <path>\q.sql` + `Key -Picker -Keys Enter`: the `q.sql` tab opened. `Click -Name clients -Mode Mouse`, `Click -Name commandes -Mode Mouse -Modifiers Ctrl`, `Click -Name commandes -Mode RightClick`: the menu shows `Supprimer 2 tables`; Esc, app killed, nothing dropped; no modifier key left down.
- Found, not fixed (product bug, out of scope): resizing the WinUI window (`Capture-Window.ps1 -Width/-Height`) while the File menu is open crashes the app: `MainWindow.SyncMenuItems` via `UpdateTitleLayout` throws "Element is already the child of another element" (`crash.log`). Worth a bug card.
