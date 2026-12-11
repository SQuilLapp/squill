# P22-16 - Data.ClickHouse: schema reading

Status: done
Depends on: P22-15

## Goal
Read a ClickHouse database into a `SchemaSnapshot` from the `system.*` tables, so the explorer, completion and the properties panel work.

Exists today (checked in the code):
- P22-15: `ClickHouseDatabaseConnection.ReadSchemaAsync` throws `NotSupportedException` (shortcut).
- Schema model in `src/Squill.Core/` (`SchemaSnapshot(DefaultSchema, Tables, ...)`, `TableInfo`, `ColumnDefinition` with `DataType`, `IsNullable`, `IsPrimaryKey`, `DefaultExpression`, `IsAutoIncrement`, `IsGenerated`; views with `Definition`; indexes; routines). Precedent readers: `src/Squill.Data.Informix/InformixSchemaReader.cs` (static `ReadAsync(IDatabaseConnection, ct)` over catalog SQL), `src/Squill.Data.MySql/MySqlSchemaReader.cs`.
- Measured in [other-engines.md](../../poc/other-engines.md): `system.tables` and `system.columns` are complete; a `MergeTree` table reports `primary_key` and `sorting_key`, and that key is **not unique**; no foreign keys.

## Design decisions (final)
- `ClickHouseSchemaReader` (internal static) over the connected database: `TableInfo` rows from `system.tables` (`engine` `View` -> `TableKind.View`, `MaterializedView` -> `TableKind.MaterializedView` (update that enum value's XML doc, which says "PostgreSQL only"), both with `as_select` as `Definition`; everything else `TableKind.Table`), columns from `system.columns` ordered by `position` (`type` as `DataType`, `Nullable(...)` -> `IsNullable = true` and the inner type kept in `DataType` as written, `default_kind` `DEFAULT` -> `DefaultExpression`, `MATERIALIZED` / `ALIAS` -> `IsGenerated`).
- **Keys**: `is_in_primary_key` is **not** mapped to `IsPrimaryKey` and `PrimaryKeyName` stays null (the key is not unique, and the grid would believe rows can be addressed); one code comment says why. No foreign keys. Data-skipping indexes from `system.data_skipping_indices` become `IndexInfo(name, IsUnique: false, columns)` (the `expr` text as the single column entry when it is not a plain column list).
- Routines: none (user-defined functions out of scope).
- `DefaultSchema` = the connected database; `TableInfo.Schema` = the database name.

## Out of scope
- Other databases than the connected one, dictionaries, projections, materialized view targets.

## Tasks
- [x] Tests first, Docker-gated `ClickHouseSchemaTests`: a `MergeTree` table with `ORDER BY id`, `Nullable(String)`, `LowCardinality(String)`, `Decimal(18,3)`, `DateTime64(3)`, `Array(Int32)`, a `DEFAULT`, a `MATERIALIZED` column, a data-skipping index, a view and a materialized view; assert the snapshot; `IsPrimaryKey` false everywhere.
- [x] Implement, replacing the P22-15 shortcut.
- [x] Run `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse`.
- [x] Recipe 2 acceptance; remove the container.

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)); Docker tests pass for real.

## Risks
- `system.columns` of a large server: filter by `database = currentDatabase()` in SQL, never in memory.

## Suggested commit message
Read ClickHouse tables, columns, views and indexes from the system tables

## Notes
- Docker tests ran for real (21/21 pass, clickhouse-server:26.11 under Podman, container removed by the harness). ClickHouse reports `Decimal(18, 3)` with a space in `system.columns`.
- `MATERIALIZED` and `ALIAS` columns get `IsGenerated` with no `DefaultExpression`; temporary tables are skipped; dictionaries would show as tables (out of scope).
- Not run: Native AOT publish (not asked by the card); the explorer/properties panel was not exercised in a head (no registration until P22-17a).
