# P22-17c - ClickHouse: query-tab flow against a container, the affected-row count and the engine parity note

Status: done
Depends on: P22-17b, P22-18

## Goal
Prove the query tab works on a real ClickHouse server through the real view-models (the shared `QueryFlowScenario`), fix the one product gap a first real run found (an `insert` of 3 rows reports "0 rows affected"), and record ClickHouse in ADR 0008 as a read-only engine. Closes the ClickHouse registration work of P22-17a and P22-17b.

Exists today (checked in the code at `1302cc7`):
- `tests/Shared/QueryFlowScenario.cs`: `QueryFlowScenario.RunAsync(provider, profile, password, QueryFlowSpec)` drives a query tab: creates `qf_t` with `create table {t} (id integer primary key, name varchar(50))` and inserts three rows **as user statements in the query tab** (allowed on ClickHouse, P22-17a decision), then asserts `Results[1].Text` contains `3` (~line 70); then run under the cursor, a failing script, named and positional parameters, cancel, 100,000 rows and export, completion. `QueryFlowSpec(HugeSql, SlowSql, Sigil, Positional, CompletionText, CompletionLabel)`; the schema of `t` falls back to `profile.Database` for engines other than SQLite, PostgreSQL and SQL Server. Precedent: `tests/Squill.Data.MySql.Tests/QueryFlowTests.cs` and its csproj (links `../Shared/QueryFlowScenario.cs` and `../Shared/ScenarioStubs.cs`, references `Squill.Sql` and `Squill.Presentation`).
- `tests/Squill.Data.ClickHouse.Tests/Squill.Data.ClickHouse.Tests.csproj` references only `Squill.Data.ClickHouse` and links `CancelScenario.cs` and `MultiResultScenario.cs`. Statements measured there (`ClickHouseConnectionTests.cs`): `SELECT number FROM system.numbers LIMIT 100000`; slow: `SELECT sleep(3), number FROM system.numbers LIMIT 1 SETTINGS function_sleep_max_microseconds_per_block = 100000000`.
- `src/Squill.Data.ClickHouse/ClickHouseDatabaseConnection.cs` `ExecuteAsync` (~line 67) creates the command from `_connection.CreateCommand()`, rewrites parameters and calls `ExecuteReaderAsync`; `ClickHouseResultReader.RecordsAffected` (~line 34) returns `_reader.RecordsAffected` once finished.
- What a first real run of this card found (Sonnet session, stopped): (1) `@who` never raised the parameter panel: **fixed by P22-18** (`1302cc7`), no work left. (2) The insert of 3 rows reports "0 rows affected": ClickHouse.Client 7.14.0 takes the count from the server's `X-ClickHouse-Summary` header, which the HTTP interface sends with the response headers, before the insert has written anything, so `written_rows` is 0. (3) The pinned server (`clickhouse-server:26.11`) **accepts** `create table ... primary key` without `ENGINE`, so the scenario needs no ClickHouse-specific SQL.
- `select 1 format JSON` fails at run time (driver forces its own format): owned by P22-24, out of scope here.
- P22-15: `@name` parameters are rewritten to `{name:Type}`; ClickHouse has no positional placeholder.
- `docs/adr/0008-engine-parity.md`: Informix is a paragraph under the matrix (~45: what ran, what is not supported), not a matrix column.
- `eng/run-docker-tests.ps1 -Engine clickhouse` exists (P22-15), image `docker.io/clickhouse/clickhouse-server:26.11`.

## Design decisions (final)
- `tests/Squill.Data.ClickHouse.Tests/QueryFlowTests.cs` (Docker-gated, `ClickHouseFixture`): provider `ClickHouseDatabaseProvider`, profile from the fixture with `Database = "default"`, spec: huge `SELECT number FROM system.numbers LIMIT 100000`, slow the `sleep` statement above with a total over 20 s (for example `SELECT sleepEachRow(1) FROM system.numbers LIMIT 30 SETTINGS max_block_size = 1, function_sleep_max_microseconds_per_block = 100000000`, kept only if measured cancellable), sigil `@`, positional `null`, completion `select * from qf_` / `qf_t`.
- The csproj gains `Squill.Sql` and `Squill.Presentation` references and the links to `QueryFlowScenario.cs` and `ScenarioStubs.cs`.
- **Affected rows (product fix, in this card).** In `ClickHouseDatabaseConnection.ExecuteAsync`, when the statement is a write (its first keyword, after whitespace and `--` / `/* */` comments, is `insert`, `update` or `delete`, case-insensitive), send the HTTP setting `wait_end_of_query=1` **on that command only** (ClickHouse.Client: `ClickHouseCommand.CustomSettings`, or whatever per-command setting the 7.14.0 package exposes: check the package, do not guess). The server then sends the summary header after the write, so it carries `written_rows`. `ClickHouseResultReader.RecordsAffected` reports that count: keep `_reader.RecordsAffected` if it now returns it, else read the command's query statistics (`ClickHouseCommand.QueryStats?.WrittenRows` or the 7.14.0 equivalent). Never set it on the connection string or on selects: `wait_end_of_query` makes the server buffer the whole result, which breaks streaming of 100,000 rows and delays cancel. Other statements keep today's value.
- **Fallback, only if the real server cannot return the count** (proved by the Docker test below failing with the setting sent, not assumed): revert the product change, add an optional `QueryFlowSpec` parameter `bool ReportsAffectedRows = true` (XML doc), and when it is `false` the scenario still asserts `Results[1]` is a `Message` but skips the `3` text check; ClickHouse passes `false`, every other engine keeps the default and runs exactly as before. Record "no affected-row count on ClickHouse" in the ADR 0008 ClickHouse paragraph, and say it **loudly** in the card's Notes and the session report (what was tried, the measured header). Never weaken or skip a step silently, never for another engine.
- A scenario step that fails on ClickHouse for any other product reason stops the card with a report.
- ADR 0008: a ClickHouse paragraph after the Informix one, same shape: what ran (`-Engine clickhouse`, server version printed by the run, connect, schema, query tab flow including the affected-row count, cancel), and what is not supported (grid editing, designer and every DDL from the UI, transactions and manual mode, schema and data compare, plans, terminal, import, security, drop tables: all refused with "ClickHouse connections are read-only in SQuilL"; `SELECT ... FORMAT <name>` until P22-24), plus not verified (TLS, SSH tunnel, Linux / macOS).

## Out of scope
- Corpus and SQL dialect (P22-18, done), parser constructs and `FORMAT JSON` (P22-24), heads (P22-19), any product change other than the affected-row fix above.

## Tasks
- [x] Tests first, at the data level: a Docker-gated test in `ClickHouseConnectionTests` that creates a table, runs `insert into ... values (1, 'a'), (2, 'b'), (3, 'c')` through `ExecuteAsync`, drains the reader and asserts `RecordsAffected == 3`; see it fail (0) on the real server. Plus a plain unit test (no Docker) of the write-statement check (insert / update / delete, leading comments and whitespace, case; `select`, `with`, `create` are not writes).
- [x] Product fix as decided; the data test passes on the real server. If it cannot, apply the fallback and stop to record it as decided.
- [x] `QueryFlowTests` as decided; see it fail before the csproj links are added, then pass.
- [x] `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` green, with the new tests run for real (a skipped Docker test is never reported as verified); record the server version.
- [x] ADR 0008 paragraph.
- [x] `rtk bypass dotnet build Squill.slnx -c Release -warnaserror` and `Squill.Windows.slnx` (0 warnings), `rtk bypass dotnet test --solution Squill.slnx -c Release` green.
- [x] Close everything (`rtk dotnet build-server shutdown`, the container).

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)) on `Squill.slnx` and `Squill.Windows.slnx`; the query-tab flow passes on a real ClickHouse server, including "3 rows affected" for the insert (or the recorded fallback); ADR 0008 paragraph written.

## Risks
- Completion of `qf_` depends on the schema refresh after the `create table`; P22-18 gave ClickHouse its identifiers and keywords, so it should pass; if it does not, record it and stop, never a weaker assertion.
- The cancel and 100,000-row steps must stay streamed: check that no select is sent with `wait_end_of_query`.

## Notes
- The Docker data test failed first on the real server (`RecordsAffected` 0 instead of 3), with and without `wait_end_of_query`. Measured: `X-ClickHouse-Summary` carries `written_rows` 3 for an insert with a body even without the setting, and `ClickHouseCommand.QueryStats.WrittenRows` is 3 while `DbDataReader.RecordsAffected` is 0. So the fix reads `QueryStats.WrittenRows` in `ClickHouseResultReader`; `wait_end_of_query=1` is still sent per command on writes only (`ClickHouseStatements.IsWrite`). No fallback was needed: ClickHouse reports the real count.
- Server: `clickhouse-server:26.11` image. The slow statement is the `sleepEachRow(1)` one, measured cancellable. Run: 38 tests, 0 skipped.

## Suggested commit message
Report affected rows on ClickHouse and run the query-tab flow there, noted in the engine parity ADR
