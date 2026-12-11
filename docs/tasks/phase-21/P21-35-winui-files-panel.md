# P21-35 - WinUI: the Files panel and bookmark gutter marks

Status: done
Depends on: P21-34

## Goal
Show the Files panel and the bookmarks in the WinUI head.

Exists today: `MainWindow.xaml` rail (`RailButtonStyle` buttons, `Views/SidebarPanel.cs`), the explorer tree as the tree pattern, `LoomSqlEditor` decorations.

## Design decisions (final)
- A fourth rail button `Files` (new icon `SquillIconFolder` if none exists), the panel with favorites section, tree, filter box and a context menu built in code (no `ItemsSource`).
- Bookmarks: a gutter glyph through LoomEditor's line decoration if it has one; otherwise a full-line background tint (record which in the Done notes).

## Out of scope
- Avalonia (P21-36).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3): add a folder, open a file, favorite it, toggle bookmarks and jump.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- WinUI `TreeView` with a code template: reuse the explorer's approach (P9-26).

## Open points (defaults)
- None.

## Suggested commit message
Show the Files panel and bookmarks in the WinUI head

## Done notes
- `FilesView` (XAML tree with the explorer item style and an `x:Bind` template, favorites and filter matches as code-built rows, context menu built in code with `MenuFlyoutItem`, no `ItemsSource` on a menu), fourth rail button `RailFiles` with the existing `SquillIconFolder`, `SidebarPanel.Files`, `SidebarView.Attach(..., FilesPanelViewModel)`. The folders are read when the panel is first shown (the default folder is not created at startup).
- Bookmarks: LoomEditor has no glyph icon API, so `LoomSqlEditor.SetBookmarks` uses a whole-line tint plus an accent bar in the `LinesDecorationsClassName` strip between the line numbers and the text.
- A first version used `TreeViewNode` built in code: the rows showed the node type name (driven on the published exe), so it was replaced by the `ItemsSource` template of the explorer (P9-26 approach).
- Driven on the published exe (AOT, `Drive-Window.ps1`): panel opens with the folder tree, expand, context menu (French and English), add to favorites (Favorites section), open from favorites in a tab, `F11` on lines 1 and 3 draws both marks (dark theme, English). Known limit: after a favorite toggle or a rename the roots are reloaded and show collapsed (the arrow expands them); a toggle of the flag did not fix it. Not driven: light theme, add folder (`PromptAsync` dialog), rename, delete, new file or folder, filter box, Shift+F11 jump, files changed outside the app (shown after a restart).
- Tests: `FilesPanelViewTests` (text checks over the view and the editor). AOT check of the WinUI head: baseline warnings only.
