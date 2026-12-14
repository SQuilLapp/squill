# P21-69 - Sql: PostgreSQL migration script from a SQLite comparison

Status: done
Depends on: P21-68

## Goal
Point 5 of the index analysis for the pair: the script that makes the PostgreSQL target match the SQLite source (tables, columns, PK, FK, indexes).

Exists today: `MigrationScriptBuilder` (same dialect, from `TableDesign`s), `PostgresDdlGenerator`, `TableDropPlan` ordering.

## Design decisions (final)
- `CrossEngineScriptBuilder.Build(comparison, accepted mappings) -> MigrationScript` (PostgreSQL text): `CREATE TABLE` for `OnlyInSource` tables in FK order, `ALTER TABLE ... ADD COLUMN` / `ALTER COLUMN ... TYPE ... USING` for different columns, PK/FK/index adds and drops; nothing for `EquivalentUnderMapping`.
- A mapping with a `Loss` not accepted by the user is left out with a comment line explaining why.
- `OnlyInTarget` items are **not dropped** unless the option `Drop extra objects` is on (default off).
- Through `TableDesign` + `PostgresDdlGenerator` where possible (no second DDL writer).

## Out of scope
- Running it (P21-70 uses the runner), data copy.

## Tasks
- [x] Golden tests; Docker-gated round trip: run the script on an empty PostgreSQL database, compare again -> no `Different` / `OnlyInSource` left.

## Acceptance criteria
- Recipe 2 common acceptance.

## Risks
- `ALTER COLUMN TYPE` on existing data may fail: the script is previewed and runs in a transaction (PostgreSQL DDL is transactional).

## Open points (defaults)
- None.

## Suggested commit message
Build the PostgreSQL migration script of a SQLite to PostgreSQL comparison

## Done notes
- `CrossEngineScriptBuilder` / `CrossEngineScriptOptions` in `Squill.Sql/Migration/`; tests `CrossEngineScriptBuilderTests`. Accepted mappings are passed as a set of type texts (`Loss.TypeText` or the source column type); a table with an unaccepted lossy column is left out whole, a lone added or altered column is left out, each with a comment.
- Docker-gated tests `CrossEngineMigrationTests` (Squill.Data.Postgres.Tests): the hand-written PostgreSQL DDL moved from P21-68, and the round trip on an empty database. Written and compiled, not run: Docker is not installed on the build machine. They build the SQLite side from a snapshot in code.
- Shortcuts: SQLite defaults copied as written; identity differences on existing columns are not scripted.
