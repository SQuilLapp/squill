# P22-17c - ClickHouse: query-tab flow against a container and the engine parity note

Status: todo
Depends on: P22-17b

## Goal
Prove the query tab works on a real ClickHouse server through the real view-models (the shared `QueryFlowScenario`), and record ClickHouse in ADR 0008 as a read-only engine. Closes the ClickHouse registration work of P22-17a and P22-17b.

Exists today (checked in the code at `ac4fa2c`):
- `tests/Shared/QueryFlowScenario.cs`: `QueryFlowScenario.RunAsync(provider, profile, password, QueryFlowSpec)` drives a query tab: creates `qf_t` with `create table {t} (id integer primary key, name varchar(50))` and inserts three rows **as user statements in the query tab** (allowed on ClickHouse, P22-17a decision), runs under the cursor, a failing script, named and positional parameters, cancel, 100,000 rows and export, completion. `QueryFlowSpec(HugeSql, SlowSql, Sigil, Positional, CompletionText, CompletionLabel)`; the schema of `t` falls back to `profile.Database` for engines other than SQLite, PostgreSQL and SQL Server. Precedent: `tests/Squill.Data.MySql.Tests/QueryFlowTests.cs` and its csproj (links `../Shared/QueryFlowScenario.cs` and `../Shared/ScenarioStubs.cs`, references `Squill.Sql` and `Squill.Presentation`).
- `tests/Squill.Data.ClickHouse.Tests/Squill.Data.ClickHouse.Tests.csproj` references only `Squill.Data.ClickHouse` and links `CancelScenario.cs` and `MultiResultScenario.cs`. Statements measured there (`ClickHouseConnectionTests.cs`): `SELECT number FROM system.numbers LIMIT 100000`; slow: `SELECT sleep(3), number FROM system.numbers LIMIT 1 SETTINGS function_sleep_max_microseconds_per_block = 100000000`.
- P22-15: `@name` parameters are rewritten to `{name:Type}`; ClickHouse has no positional placeholder.
- `docs/adr/0008-engine-parity.md`: Informix is a paragraph under the matrix (~45: what ran, what is not supported), not a matrix column.
- `eng/run-docker-tests.ps1 -Engine clickhouse` exists (P22-15), image `docker.io/clickhouse/clickhouse-server:26.11`.

## Design decisions (final)
- `tests/Squill.Data.ClickHouse.Tests/QueryFlowTests.cs` (Docker-gated, `ClickHouseFixture`): provider `ClickHouseDatabaseProvider`, profile from the fixture with `Database = "default"`, spec: huge `SELECT number FROM system.numbers LIMIT 100000`, slow the `sleep` statement above with a total over 20 s (for example `SELECT sleepEachRow(1) FROM system.numbers LIMIT 30 SETTINGS max_block_size = 1, function_sleep_max_microseconds_per_block = 100000000`, kept only if measured cancellable), sigil `@`, positional `null`, completion `select * from qf_` / `qf_t`.
- The csproj gains `Squill.Sql` and `Squill.Presentation` references and the links to `QueryFlowScenario.cs` and `ScenarioStubs.cs`.
- If a scenario step fails on ClickHouse only because of its SQL text (for example the `create table` without `ENGINE`, if the pinned server rejects it), add an **optional** `QueryFlowSpec` parameter whose default is today's text, so the other engines run exactly as before; never skip or weaken a step for another engine. A step that cannot pass on ClickHouse for a product reason stops the card with a report.
- ADR 0008: a ClickHouse paragraph after the Informix one, same shape: what ran (`-Engine clickhouse`, server version printed by the run, connect, schema, query tab flow, cancel), and what is not supported (grid editing, designer and every DDL from the UI, transactions and manual mode, schema and data compare, plans, terminal, import, security, drop tables: all refused with "ClickHouse connections are read-only in SQuilL"), plus not verified (TLS, SSH tunnel, Linux / macOS).

## Out of scope
- Corpus and SQL dialect (P22-18), heads (P22-19), any product change other than an optional scenario parameter.

## Tasks
- [ ] Tests first: `QueryFlowTests` as decided; see it fail before the csproj links are added.
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` green, with the new test run for real (a skipped Docker test is never reported as verified); record the server version.
- [ ] ADR 0008 paragraph.
- [ ] `rtk bypass dotnet build Squill.slnx -c Release -warnaserror` and `Squill.Windows.slnx` (0 warnings), `rtk bypass dotnet test --solution Squill.slnx -c Release` green.
- [ ] Close everything (`rtk dotnet build-server shutdown`, the container).

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)) on `Squill.slnx` and `Squill.Windows.slnx`; the query-tab flow passes on a real ClickHouse server; ADR 0008 paragraph written.

## Risks
- Completion of `qf_` depends on the schema refresh after the `create table`; if it fails because the ClickHouse identifiers or keywords are still ANSI (P22-18 not done yet), record it and use a completion text that does not depend on the dialect, never a weaker assertion.

## Suggested commit message
Run the query-tab flow on ClickHouse and note it in the engine parity ADR
