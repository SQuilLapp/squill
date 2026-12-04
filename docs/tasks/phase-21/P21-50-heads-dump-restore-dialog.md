# P21-50 - WinUI and Avalonia: export DDL, dump and restore dialogs

Status: done
Depends on: P21-48, P21-49

## Goal
Reach the dump and restore features from the explorer in both heads.

Exists today: explorer menus on connection, database and schema rows; the import wizard windows (P18-26, P18-27) as the multi-step dialog pattern.

## Design decisions (final)
- Explorer menu on a database/schema: `Export DDL...`, `Dump...`, `Restore...`; on a table: `Export DDL...`.
- Dump dialog: method (`Generated SQL` / engine tool with its detected version or `not found`), tables check list, options, file path, `Start`; a progress view with the log; `Cancel`.
- Restore dialog: file, target, method; starts the script runner or the tool; production confirmation as usual.
- `DumpDialogViewModel` and `RestoreDialogViewModel` are written in this card (Presentation, tests first) over the services of P21-48 and P21-49; then both heads draw them. If the card runs past half a session after the view-models, stop and split the heads into a `P21-97+` card (status `partial`).

## Out of scope
- None.

## Tasks
- [x] Tests; drive both exes (recipe 3) on the SQLite scenario (generated dump and `VACUUM INTO`).
- [x] README section "Backup and restore" (short), `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- File pickers not drivable: type the path.

## Open points (defaults)
- None.

## Suggested commit message
Add the export DDL, dump and restore dialogs to both heads

## Done notes
- Presentation: `DumpDialogViewModel` (generated SQL / `VACUUM INTO` / `BACKUP DATABASE` / engine tool with detected version or "not found", table check list, options, file, log, cancel) and `RestoreDialogViewModel` (script runner or engine tool or `RESTORE DATABASE`, production confirmation for the last two); explorer commands `ExportDdl`, `Dump`, `Restore`; `IDialogService.ShowDumpAsync` / `ShowRestoreAsync`; `SessionManager.ResolvePasswordAsync` made public for the tool password.
- Heads: `DumpWindow` and `RestoreWindow` in both, menus on database/schema (Export DDL, Dump, Restore) and table (Export DDL).
- Driven on the published (Native AOT) exes, SQLite scenario: Avalonia and WinUI, generated dump (6 tables, 6 INSERT statements), `VACUUM INTO` copy (45056 bytes), restore of the dump as a script in a query tab. Avalonia: the table check boxes use a TextBlock content (a string would take `_` for an access key); that one-line fix was built and AOT-checked after the drive, not re-driven.
- Not driven: engine tools (`pg_dump`, `mysqldump`, `pg_restore`, `psql`, `mysql`: no server on this machine), SQL Server statements, the production confirmation dialog (covered by view-model tests), the `Export DDL...` item in the heads (same dialog with the DDL-only flag, covered by a view-model test), file pickers (path typed).
