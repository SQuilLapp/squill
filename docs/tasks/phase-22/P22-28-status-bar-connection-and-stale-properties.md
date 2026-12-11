# P22-28 - Status bar shows another connection's name; Properties panel keeps a dropped table

Status: todo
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
- [ ] Failing tests, fix, drive on both heads.
- [ ] Build `-warnaserror`, tests.

## Suggested commit message
Show the active connection in the status bar and clear Properties for dropped tables
