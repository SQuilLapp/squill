# P21-68 - Core: cross-engine comparer ("equivalent under mapping")

Status: done
Depends on: P21-67

## Goal
Point 4 of the index analysis for the SQLite to PostgreSQL pair: compare a SQLite schema with a PostgreSQL schema through the neutral model and explain each difference.

Exists today: `SchemaComparer` / `SchemaComparison` (same dialect, strict equality), the type mapper of P21-67.

## Design decisions (final)
- `CrossEngineComparer.Compare(source snapshot, target snapshot, mapping options) -> CrossEngineComparison`: tables matched by name (case-insensitive for the pair, as both fold to lower case in practice for SQLite-created names), columns by name; verdict per item `Equal`, `EquivalentUnderMapping` (with the mapping used), `Different` (with the reason), `OnlyInSource`, `OnlyInTarget`; primary keys, foreign keys (columns and referenced table; referential actions compared), indexes (columns, unique; names ignored).
- Normalization (point 3) only for what the pair needs: `INTEGER PRIMARY KEY` vs `bigint GENERATED ... AS IDENTITY` / `serial` = equivalent; defaults compared as normalized text with a warning when not equal.
- Reuses the result shape of `SchemaComparison` where possible so the compare view can show it (P21-70).

## Out of scope
- Views, routines, triggers, check constraints.

## Tasks
- [x] Tests over two snapshots built in code (every verdict); the Docker-gated test moves to P21-69 (Core.Tests has no Docker harness): the SQLite scenario vs a PostgreSQL database created from it by hand-written DDL.

## Acceptance criteria
- Recipe 2 common acceptance.

## Risks
- Name matching: a SQLite table `Clients` vs PostgreSQL `clients` - match case-insensitively but report the case difference.

## Open points (defaults)
- None.

## Suggested commit message
Compare a SQLite schema with a PostgreSQL schema through the neutral type model

## Done notes
- `CrossEngineComparer` / `CrossEngineComparison` / `CrossEngineItem` in `Squill.Core/Schema/CrossEngine/`; tests `CrossEngineComparerTests`. Own result shape (verdict per item) instead of `SchemaComparison`, which has no verdicts.
- The Docker-gated SQLite vs PostgreSQL test is not written: Core.Tests has no Docker harness; do it with the migration script in P21-69.
- Index and primary-key comparison: the unique index over exactly the primary-key columns is skipped on both sides.
