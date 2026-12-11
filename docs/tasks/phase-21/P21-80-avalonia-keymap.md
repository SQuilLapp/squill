# P21-80 - Avalonia: keys through the keymap and the Keymap settings page

Status: done
Depends on: P21-78, P21-79

## Goal
Same as P21-79 in the Avalonia head (grep `Key.` checks and `KeyBinding`s), then README and changelog lines.

Exists today: Avalonia key handlers and `SettingsWindow.axaml`.

## Design decisions (final)
- Same inventory rule and settings page; `Cmd` displayed on macOS.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests (`KeymapKeyTests`); publish and drive (recipe 3).
- [x] README line (settings), `CHANGELOG.md` line.

## Done notes
- `Services/KeymapInput.cs` (service, `Matches`, `Gesture`, `Follow`), `KeyBindingSet` (key bindings rebuilt on every keymap change) and `Services/KeyNames.cs` (gesture names <-> `Key`, Ctrl <-> Cmd swap on macOS for bindings; menu hints keep Control because the macOS native menu turns it into Cmd). XAML `KeyBinding`s and `InputGesture`s were moved to code; `KeymapKeyTests` scans `Key.` and XAML for hard-coded keys (allow-list in the test).
- AltGr: a Right Alt key-down tracked at the top level; Ctrl+Alt with Right Alt down never forms a gesture.
- The macOS native menu is mirrored once at start, so a changed key shows there after a restart.
- Deleted the catalog `*Shortcut` keys and `QueryTabViewModel.CommitShortcut/RollbackShortcut`.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-79.

## Open points (defaults)
- None.

## Suggested commit message
Route Avalonia shortcuts through the keymap and add the Keymap settings page
