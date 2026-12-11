# P22-14 - Presentation: offer the MySQL to PostgreSQL pair in schema compare, proof and docs

Status: done
Depends on: P22-13

## Goal
Let the schema compare tab pick a MySQL (or MariaDB) source with a PostgreSQL target, prove the round trip on real servers, and update the docs. The heads need no code change: they bind only to the review rows, the cross rows and `PairMessage`.

Exists today (checked in the code):
- `src/Squill.Presentation/Compare/SchemaCompareViewModel.CrossEngine.cs`: `private static bool IsPair(CompareEndpoint? source, CompareEndpoint? target) => source?.Dialect == Sqlite && target?.Dialect == PostgreSql`; `IsCrossEngine`; `PairMessage` -> `compare.pair.unsupported`; `BuildReview` uses static `SqliteTypes` / `PostgresTypes`; `WithOverrides` rewrites the source column type with `SqliteTypes.FromNeutral(PostgresTypes.ToNeutral(type).Type)`; `ShowCross` calls `CrossEngineComparer.Compare(..., new CrossEngineNames())`.
- `SchemaCompareViewModel.cs`: `Targets` filter `e.Dialect == Source.Dialect || IsPair(Source, e)` (~line 174), `CanCompare` (~228), `ContinueCross` branch (~265), `BuildScript` calls `CrossEngineScriptBuilder.Build(...)` (~625).
- `MappingReviewRowViewModel.OverrideChoices`: fixed PostgreSQL type list (valid for any PostgreSQL target).
- UiText: `compare.pair.unsupported` ("Only a SQLite source can be compared with a PostgreSQL target", EN line ~1279, FR ~1288).
- Tests: `tests/Squill.Presentation.Tests/Compare/SchemaCompareCrossEngineTests.cs` (`OtherPairs_AreRefusedWithAMessage` uses a MySQL **target**: still refused); Docker-gated `tests/Squill.Data.Postgres.Tests/CrossEngineMigrationTests.cs` (SQLite side built in code as `TableInfo[]`, two tests, never run so far).
- Docs: task index "Not built" of phase 21 ("cross-engine pairs other than SQLite to PostgreSQL"), ADR 0015 line ~39, `docs/ideas.md` line 5, README compare section, `CHANGELOG.md`.

## Design decisions (final)
- `IsPair` becomes `CrossEnginePair.For(source.Dialect, target.Dialect) is not null`; `BuildReview`, `WithOverrides` (`pair.Source.FromNeutral(pair.Target.ToNeutral(type).Type)`), `ShowCross` and `BuildScript` take the pair from the two endpoints. MariaDB is a `MySql` endpoint and is accepted.
- `compare.pair.unsupported` text: "Only a SQLite or MySQL source can be compared with a PostgreSQL target" (FR equivalent). `compare.review.hint` unchanged.

## Out of scope
- Head code (none needed; if a drive shows a head problem, record it and card it as `P22-24` onwards), other pairs.

## Tasks
- [x] Tests first in `SchemaCompareCrossEngineTests.cs`: a MySQL source offers PostgreSQL targets, the review lists the MySQL losses, an override changes the generated script, the script is built through the MySQL pair; a PostgreSQL source with a MySQL target is still refused.
- [x] Implement.
- [x] Docker-gated proof in `tests/Squill.Data.Postgres.Tests/CrossEngineMigrationTests.cs`: a MySQL source snapshot built in code (as the SQLite one, from the `all_types` shapes plus two tables with a foreign key, an `enum` accepted as text, a duplicated index name), apply the script to the PostgreSQL container, compare again: no difference. Run `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres -Filter '--filter-class *CrossEngineMigrationTests'` (this also runs the two SQLite tests for the first time: record their result). A skipped Docker test is never reported as verified.
- [x] Docs: README compare line, `CHANGELOG.md` line, ADR 0015 note, `docs/ideas.md` (second pair built, PostgreSQL to SQLite still open), and the phase 21 "Not built" line of the task index.
- [x] Recipe 2 acceptance; close the container, `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the Docker proof passes for real.

## Risks
- A real MySQL read (not a snapshot built in code) is not part of this card: no test project references both MySQL and PostgreSQL providers. Write `not verified against a live MySQL read` in the Done notes.

## Suggested commit message
Offer the MySQL to PostgreSQL pair in the cross-engine schema compare

## Done notes
- Docker proof run on Podman (`eng/run-docker-tests.ps1 -Engine postgres -Filter '--filter-class *CrossEngineMigrationTests'`): 3 passed, 0 skipped (the two SQLite tests pass for the first time, plus the new `MySqlAppliedScript_LeavesNoDifference`).
- Not verified against a live MySQL read: the MySQL snapshot is built in code.
- `MySqlSchemaReader` does not put the `on update` EXTRA text into DefaultExpression, so the ON UPDATE rewrite is only tested with a synthetic default.
- Overrides are applied as the source type that maps back exactly; for MySQL `uuid` is not round-trippable (char(36) reads back as text), so the presentation test overrides to `jsonb`.
