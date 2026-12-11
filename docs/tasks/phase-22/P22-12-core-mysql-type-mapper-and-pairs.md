# P22-12 - Core: MySQL type mapper and a pair table for the cross-engine compare

Status: done
Depends on: P21-72

## Goal
Second pair of the cross-engine schema compare, **MySQL (and MariaDB) to PostgreSQL**, one of the two the task index names as next ("the other pairs stay open, ... for example PostgreSQL to SQLite or MySQL to PostgreSQL"). MySQL to PostgreSQL is taken because its target side (PostgreSQL DDL, the script builder) is reused unchanged; PostgreSQL to SQLite needs a table-rebuild script and stays open. This card adds the MySQL type mapper and replaces the hard-coded SQLite / PostgreSQL mappers of the comparer by a small pair table.

Exists today (checked in the code at `14f14d9`):
- `src/Squill.Core/Schema/CrossEngine/`: `NeutralType` (`NeutralFamily` `WholeNumber, DecimalNumber, FloatingPoint, Text, Binary, Boolean, Date, Time, DateTime, DateTimeOffset, Json, Uuid, Unknown`; `WholeNumber.Precision` = bit width 16/32/64, `FloatingPoint.Precision` = mantissa bits 24/53), `Loss` / `LossKind { LengthUnknown, PrecisionUnknown, AffinityGuess, NoEquivalent }` with `Loss.Code` -> `CoreMessageCodes.CrossEngineLoss*` (EN and FR texts), `ITypeMapper` (`Dialect`, `ToNeutral(string typeText, bool isSinglePrimaryKey = false)`, `FromNeutral(NeutralType)`), `SqliteTypeMapper`, `PostgresTypeMapper`, internal `TypeText.Parse(text)` -> `(Name, First, Second)` (`int unsigned` -> name `int unsigned`; `tinyint(1)` -> `tinyint`, 1; `enum('a','b')` -> `enum`, no arguments; `decimal(10,2) unsigned` -> `decimal unsigned`, 10, 2), `CrossEngineNames(string TargetSchema = "public")`.
- `CrossEngineComparer.Compare(SchemaSnapshot source, SchemaSnapshot target, CrossEngineNames names)`: `CompareColumn` calls static `Sqlite.ToNeutral` and `Postgres.ToNeutral` / `FromNeutral` directly; the rest is engine-neutral (auto-increment OR'ed from the column flag, source tables not filtered by schema, target filtered to `names.TargetSchema`, primary-key unique index skipped, defaults through `NormalizeDefault` - a `shortcut:` that strips parentheses and `::` casts).
- MySQL schema reading (`src/Squill.Data.MySql/MySqlSchemaReader.cs`): `DataType` = `COLUMN_TYPE` without integer display width (`int unsigned`, `tinyint(1)` kept, ``enum('sad','ok','happy')``, `set(...)`, `bit(1)`, `year`, `json`; MariaDB reports `json` as `longtext`), `IsAutoIncrement` from `EXTRA`, `TableInfo.Schema` = the database.
- Tests: `tests/Squill.Core.Tests/Schema/TypeMapperTests.cs`, `CrossEngineComparerTests.cs` (12 facts).

## Design decisions (final)
- New `CrossEnginePair` (sealed record: `ITypeMapper Source`, `ITypeMapper Target`) with `static CrossEnginePair? For(DatabaseDialect source, DatabaseDialect target)`: `(Sqlite, PostgreSql)` and `(MySql, PostgreSql)` only, `null` otherwise. `CrossEngineComparer.Compare` gets an overload with a `CrossEnginePair pair` parameter; the existing three-argument overload stays and uses the SQLite pair (no caller breaks). Inside, `Sqlite` / `Postgres` become `pair.Source` / `pair.Target`.
- New `MySqlTypeMapper : ITypeMapper` (`Dialect = MySql`). `ToNeutral`, never throws (unknown -> `Unknown` + `NoEquivalent`):
  - `tinyint` -> WholeNumber 16; `tinyint(1)` -> Boolean; `smallint` -> 16; `mediumint`, `int`, `integer` -> 32; `bigint` -> 64. Unsigned: `tinyint unsigned` -> 16, `smallint unsigned` -> 32, `mediumint unsigned` -> 32, `int unsigned` -> 64 (no loss: widening), `bigint unsigned` -> DecimalNumber(20, 0) with new loss `UnsignedWidened`; `decimal ... unsigned` -> DecimalNumber with loss `UnsignedWidened` (the sign constraint is dropped).
  - `bit(1)` -> Boolean; `bit(n > 1)` -> Binary.
  - `decimal(p,s)` / `numeric` -> DecimalNumber(p, s); `float` -> FloatingPoint 24; `double`, `real` -> 53.
  - `char(n)`, `varchar(n)` -> Text(n); `tinytext`, `text`, `mediumtext`, `longtext` -> Text; `enum(...)`, `set(...)` -> Text with new loss `EnumAsText` (the allowed values are not carried).
  - `binary`, `varbinary`, `tinyblob`, `blob`, `mediumblob`, `longblob` -> Binary.
  - `date` -> Date; `time` -> Time with new loss `TimeRange` (MySQL `time` spans +-838 hours); `datetime(n)` -> DateTime; `timestamp(n)` -> DateTime (MySQL stores UTC but returns session time: no offset is kept, no loss); `year` -> WholeNumber 16.
  - `json` -> Json; `longtext` from MariaDB stays Text (no guess).
- `MySqlTypeMapper.FromNeutral` exists for the review overrides (P22-14): the inverse of the table above (`Boolean` -> `tinyint(1)`, `Uuid` -> `char(36)` with `NoEquivalent`, `DateTimeOffset` -> `datetime` with `NoEquivalent`, `Json` -> `json`).
- The three new `LossKind`s get codes in `src/Squill.Core/CoreMessageCodes.cs`, EN and FR texts, and arms in `Loss.Code`.

## Out of scope
- The script builder (P22-13), the view-model (P22-14), PostgreSQL to SQLite, MySQL as a target, normalising MySQL defaults (still the `NormalizeDefault` shortcut: write the cases seen as warnings in the tests' comments).

## Tasks
- [x] Tests first: `TypeMapperTests` theory rows for every MySQL type above (from the `all_types` table of `tests/Shared/SampleSchema/mysql.sql` plus unsigned variants and MariaDB `longtext`), `FromNeutral` rows, the three new loss codes in `LossCodes_AreTheCrossEngineMessageCodes`; `CrossEnginePairTests` (`For` returns the two pairs and `null` for any other); a `CrossEngineComparerTests` case with a MySQL snapshot built in code (`int unsigned auto_increment` key, `tinyint(1)`, `enum`, `datetime(3)`, a foreign key) against an equivalent PostgreSQL snapshot giving `EquivalentUnderMapping` rows and the expected losses. The existing 12 facts stay green unchanged.
- [x] Implement; XML doc everywhere.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the SQLite pair behaves exactly as before.

## Risks
- `TypeText.Parse` appends words after the parenthesis to the name (`decimal unsigned`): match on the parsed name, and add `zerofill` handling only as "ignore the word" (MySQL 8 deprecated it).

## Suggested commit message
Map MySQL column types for the cross-engine compare and pick mappers by dialect pair

## Done notes
All tasks run (build -warnaserror 0 warnings, 6155 tests, 0 failed; Docker-gated tests skipped as usual). No AOT publish: Core-only card. Cref of `CrossEngineComparer.Compare` in two doc comments now names the three-argument overload (CS0419 with the new overload).
