# P22-27 - Dropping a table that a view uses makes the schema refresh fail and the explorer stay stale

Status: done
Depends on: P22-23

## Goal
Found by the P22-23 Avalonia drive (SQLite, local file). Selecting `clients`, `commandes`, `factures`, `lignes_commande` (all the tables the view `v_ca_par_client` reads) and `m_a`, then `Delete` and `OK`: the five tables are dropped and committed (checked with the `sqlite3` CLI), but the dialog `Suppression impossible` appears with `SQLite Error 1: 'no such table: main.clients'`, the explorer keeps listing the dropped tables, the selection stays and the Properties panel keeps showing `clients`. Cause (reproduced with the CLI: `pragma table_info(v_ca_par_client)` fails after `drop table clients`): the view is now broken and the schema refresh after the drop throws (`DropTablesCoreAsync` puts the refresh error in `failure` and shows it as a failed drop, although the drop succeeded). The confirmation text itself warns that views are not checked.

## Design decisions (final)
- A dangling view must not abort the schema read (SQLite and the other engines whose reader asks per view): the view is listed without columns, or with a marker, and the refresh succeeds.
- A refresh failure after a successful drop is not reported as `Suppression impossible`; the explorer is reloaded with what could be read.
- Test first in `Squill.Data.Tests` (SQLite reader on a database whose view reads a dropped table) and in `WorkspaceDropTablesTests`.

## Out of scope
- Dropping views, `CASCADE`.

## Tasks
- [x] Failing tests (`SqliteSchemaReaderTests`, `WorkspaceDropTablesTests`), fix in the SQLite schema reader (a view whose columns cannot be read is listed empty) and in the drop flow (refresh failure: dropped tables removed from the session schema, explorer reloaded, error shown under `workspace.refreshFailed`, not `dropFailed`).
- [x] Drive again on the Avalonia exe with the same selection (done in P22-28: published AOT exe, throwaway SQLite data `local-sqlite`, `clients`, `commandes`, `factures`, `lignes_commande` and `m_a` selected with Ctrl+click, `Delete`, `OK`): no `Suppression impossible` dialog, the explorer reloaded without the five tables (view `v_ca_par_client` still listed), `sqlite3 .tables` shows only `produits`, `stocks` and the view.
- [x] Build `-warnaserror`, tests.

## Suggested commit message
Keep the schema refresh working when a view reads a dropped table
