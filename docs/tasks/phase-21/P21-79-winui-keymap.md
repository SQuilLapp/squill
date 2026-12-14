# P21-79 - WinUI: keys through the keymap and the Keymap settings page

Status: done
Depends on: P21-78

## Goal
The WinUI head reads its shortcuts from `KeymapService` and shows the keymap page in Settings.

Exists today: key handlers in `MainWindow.xaml.cs`, `QueryTabView.cs`, the grid and the palette; `SettingsWindow.xaml`.

## Design decisions (final)
- Inventory every hard-coded key check in `src/Squill.App.WinUI` (grep `VirtualKey.`), route each through `Matches`; a text-check test fails if a `VirtualKey.` comparison remains outside an allow-list (editor-internal, dialog `Enter`/`Esc`).
- Settings: a `Keymap` page (list, filter, record by capturing `KeyDown` on a focused box, reset), tooltips and menus show `Display(actionId)`.

## Out of scope
- Avalonia (P21-80).

## Tasks
- [x] Tests (`KeymapKeyTests`: allow-list scan of `VirtualKey.`, gesture/virtual-key mapping, settings page); publish (Native AOT) and drive (recipe 3): `Run` remapped to `F5` shows the conflict warning with `Run (alternative key)`, `Enter` is refused as reserved, reset restores `Ctrl+Enter`; `Run` remapped to `Ctrl+R`: `Ctrl+Enter` no longer runs, `Ctrl+R` runs (12 rows).

## Done notes
- Inventory added to `KeymapService.Defaults`: `query.goToDefinition` (F12), `query.findUsages` (Shift+F12), `query.findUsagesAlt` (Alt+F7), `query.goToDefinitionInDesigner`, `query.rename`, `grid.copyAgain`, `grid.editCell` (F2), `grid.clearCells` (Delete), `grid.deleteRows`, `grid.addRow`, `grid.addRowAlt`, `designer.renameColumn`, `designer.editName` (F2), `designer.moveColumnUp/Down`, `schema.nextDifference/previousDifference` (F7), `monitor.pause`, `monitor.terminate`, `explorer.dropTables`. New scopes `Designer`, `Explorer`, `Monitor`, `Compare` (the same key may be bound in several views); `designer.addColumn` moved from `Global` to `Designer`.
- Remaining `VirtualKey.` uses (see the allow-list in `KeymapKeyTests`): reserved or standard keys (Enter, Esc, Tab, Space, arrows, Home/End/Page, Ctrl+A/C/V/X/Z/Y), the OS context-menu key, the palette's own modal keys, editor-internal keys (`Editors/`), `Ctrl+0` of the ER diagram and `Ctrl+1..9` of the home cards.
- AltGr (Right Alt + the Ctrl Windows adds) never forms a gesture, so French AltGr characters are not shortcuts.
- Palette: `PaletteActionRegistry.ShortcutOf` reads the keymap. The catalog `*Shortcut` keys and `QueryTabViewModel.CommitShortcut/RollbackShortcut` stay until P21-80 (the Avalonia head still reads them) and are deleted there.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- AltGr chords on French keyboards (P20-15): do not treat `Ctrl+Alt` from AltGr as a gesture.

## Open points (defaults)
- None.

## Suggested commit message
Route WinUI shortcuts through the keymap and add the Keymap settings page
