# P22-13 - Sql: PostgreSQL migration script from a MySQL comparison

Status: todo
Depends on: P22-12

## Goal
Make the cross-engine migration script builder work for the MySQL to PostgreSQL pair of P22-12.

Exists today (checked in the code):
- `src/Squill.Sql/Migration/CrossEngineScriptBuilder.cs`: `static MigrationScript Build(SchemaSnapshot source, SchemaSnapshot target, CrossEngineNames names, CrossEngineComparison comparison, IReadOnlySet<string> acceptedLosses, CrossEngineScriptOptions options)`; target side PostgreSQL-specific (`const DatabaseDialect Pg`, `DdlGenerators.For(Pg)`, `BEGIN;` / `COMMIT;`); source side SQLite-specific in two places: `MapColumn` calls a static `Sqlite.ToNeutral`, and `Index()` renames `sqlite_autoindex*` indexes.
- Tests: `tests/Squill.Sql.Tests/Migration/CrossEngineScriptBuilderTests.cs` (golden text for new tables, equivalent schema, alter, extra objects, lossy mapping left out unless accepted, reference cycle).
- P22-12: `CrossEnginePair`, `MySqlTypeMapper`.

## Design decisions (final)
- `Build` gets an overload with a `CrossEnginePair pair` parameter; the existing overload uses the SQLite pair. `MapColumn` uses `pair.Source.ToNeutral`; the `sqlite_autoindex` rename runs only when `pair.Source.Dialect == Sqlite`.
- **Index names**: MySQL index names are unique per table, PostgreSQL per schema. When two created indexes share a name in the script (or a created index name already exists in the target snapshot on another table), the later ones are written as `<table>_<index>` (quoted, truncated to 63 bytes like PostgreSQL does, with a comment line `-- index <old> renamed to <new>: index names are unique per schema in PostgreSQL`).
- **Defaults** from MySQL are copied as today, except two rewrites that would otherwise fail on PostgreSQL: on a column mapped to `boolean`, default `0` / `'0'` -> `false` and `1` / `'1'` -> `true`; `CURRENT_TIMESTAMP` (any case, with optional `(n)`) -> `CURRENT_TIMESTAMP`; MySQL `ON UPDATE CURRENT_TIMESTAMP` has no PostgreSQL column equivalent: dropped with a comment line in the script. Any other default is copied as written (shortcut comment: upgrade when a real default fails).
- MySQL `TableInfo.Schema` (the database name) never appears in the script: tables are written in `names.TargetSchema`, as for SQLite.

## Out of scope
- The view-model (P22-14), triggers, views, routines, data.

## Tasks
- [ ] Tests first in `CrossEngineScriptBuilderTests.cs`: a golden script for a MySQL source (two tables with an index named `idx_name` each, `tinyint(1) default 0`, `datetime default CURRENT_TIMESTAMP on update CURRENT_TIMESTAMP`, `int unsigned auto_increment` primary key, `enum` accepted and not accepted, a foreign key); the SQLite tests unchanged.
- [ ] Implement.
- [ ] Recipe 2 acceptance.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the golden script is valid PostgreSQL (proved for real by P22-14's Docker test).

## Risks
- Truncating to 63 bytes can create a new collision: append `_2`, `_3` until unique and test it.

## Suggested commit message
Build PostgreSQL migration scripts from a MySQL cross-engine comparison
