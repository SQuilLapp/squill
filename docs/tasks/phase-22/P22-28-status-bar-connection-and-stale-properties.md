# P22-28 - Status bar shows another connection's name; Properties panel keeps a dropped table

Status: partial
Depends on: P22-23

## Goal
Two small defects seen on the published Avalonia head during P22-23 (the first matches the WinUI note of P22-22, "status bar showed STAGING next to local-sqlite"):
1. With two SQLite connections open (`local-sqlite` Local, then `sqlserver-dev` Development opened by double click), the new query tab is the `sqlserver-dev` one, but the status bar reads `DEV | local-sqlite | Ready`: the environment is the active session's, the connection name is the first one's.
2. After a drop (and after a multi-delete that cleared the selection) the Properties panel still shows the dropped table (`m_a`, `clients`) with its columns.

## Design decisions (final)
- Find the binding that takes the name from the wrong session; fix both heads if shared, with a Presentation test. Clear or retarget the Properties panel when its table leaves the schema.

## Out of scope
- Other status bar content.

## Tasks
- [x] Failing tests, fix: `WorkspaceViewModel.ShownSession` (the tab's session, else `ActiveSession`) feeds the status bar name and server version in both heads, so it matches `ActiveEnvironment` (cause: the explorer selection moved `ActiveSession` to another connection while the environment followed the tab); `ExplorerTreeViewModel.Reload` clears or retargets `SelectedNode` when its node left the tree and both `MainWindow`s hide Properties on `SelectedNode == null`. Tests: `ShownSession_FollowsTheTabNotTheExplorerSelection`, `SelectedNode_is_cleared_when_a_reload_removes_its_table`.
- [x] Driven on Avalonia (published AOT exe, SQLite): with `local-sqlite` and `sqlserver-dev` open and a `local-sqlite` table selected the status bar reads `DEV | sqlserver-dev | Ready`; after dropping five tables the Properties panel is hidden.
- [ ] Not driven on WinUI (same shared Presentation fix and head hook, covered by the Presentation tests; the WinUI build is green).
- [x] Build `-warnaserror` (both solutions), tests.

## Suggested commit message
Show the active connection in the status bar and clear Properties for dropped tables
