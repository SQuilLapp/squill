# P21-36 - Avalonia: the Files panel and bookmark gutter marks

Status: done
Depends on: P21-34, P21-35

## Goal
Same as P21-35 in the Avalonia head, then README and changelog lines.

Exists today: `MainWindow.axaml` rail (`RadioButton`s, `OnRailChecked`, `Sidebar.ShowPanel`), `AvaloniaSqlEditor`.

## Design decisions (final)
- Same panel and menus; bookmarks drawn by an AvaloniaEdit left-margin glyph.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README "Script files" section completed with the panel and bookmarks, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-35.

## Open points (defaults)
- None.

## Suggested commit message
Show the Files panel and bookmarks in the Avalonia head

## Done notes
- `FilesView` (tree, favorites list, filter box, add-folder button; one `TreeDataTemplate` row shared by the three lists, context menu filled in code when it opens), fifth rail `RadioButton` `RailFiles` with `SquillIconFolder`, `SidebarPanel.Files`, `SidebarView.Attach(..., FilesPanelViewModel)`. The folders are read when the panel is first shown.
- The card says "AvaloniaEdit": the head uses LoomEditor, which has no glyph icon API, so `AvaloniaSqlEditor.SetBookmarks` draws a whole-line tint plus an accent bar in the strip between the line numbers and the text, as the WinUI head does.
- An Avalonia tree row only shows an arrow once it has children, so opening a folder also reads its sub-folders one level ahead (shortcut comment in `FilesView`).
- Driven on the published AOT exe (dark, English, Windows): panel opens with favorites and the folder tree, the arrow of a sub-folder, double-click on a favorite opens the file in a tab on the active connection, `F11` on lines 1 and 3 draws both marks. Not driven: light theme, add folder (`PromptAsync` dialog), context menu in the real window (covered by a headless test of the items), rename, delete, new file or folder, filter box, `Shift+F11`, files changed outside the app, French.
- Tests: `FilesPanelUiTests` (rail button, panel wiring, context menu items per node, `SetBookmarks`). AOT publish: baseline warnings only.
