# P22-15 - Data.ClickHouse: connection, execute and stream (read-mostly)

Status: done
Depends on: P21-13

## Goal
First ClickHouse card (`docs/ideas.md` engine list; [other-engines.md](../../poc/other-engines.md) verdict `go`, read-only first, measured under Native AOT). Create `Squill.Data.ClickHouse` with an `IDatabaseConnection` over `ClickHouse.Client` that connects, runs one statement, streams typed rows and cancels, proved against a container. No dialect registration yet (P22-17a), no schema reading yet (P22-16).

Exists today (checked in the code):
- Probe `tools/Squill.AotProbe.ClickHouse` (`ClickHouse.Client` 7.14.0, in no solution): measured publish with only the package's IL2104 / IL3053, connect, `ServerVersion`, typed `system.numbers` query (`UInt64`, `String`, `Decimal64(3)` returned as `ClickHouseDecimal`, `DateTime64(3, UTC)`, `Nullable(UInt8)`), `system.tables`. Container `docker.io/clickhouse/clickhouse-server` with `CLICKHOUSE_USER` / `CLICKHOUSE_PASSWORD`, ports 8123 (HTTP) and 9000.
- Contracts in `src/Squill.Data/`: `IDatabaseConnection : IAsyncDisposable` (`ServerVersion`, `ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken)` - one statement, parameters arrive as `@name` text; `ReadSchemaAsync`; `ListDatabasesAsync`), `IResultReader` (`Columns`, `RecordsAffected`, `ReadBatchAsync(maxRows, ct)`, default `Messages`, `NextResultAsync`). Optional interfaces (`ITransactionProbe`, `IPlanReader`, `IActivityReader`, `ISecurityReader`) are **not** implemented by this engine.
- Precedent project layout: `src/Squill.Data.Informix` (minimal csproj, `InternalsVisibleTo` its tests) and `tests/Squill.Data.Informix.Tests/InformixFixture.cs` (generic Testcontainers `ContainerBuilder`, `DockerGate` in the same file, readiness by real connect).
- `eng/run-docker-tests.ps1`: `ValidateSet` (line 13) and `$projects` map (line 20); `Directory.Packages.props` (central versions); `docs/architecture.md` "Verified stable versions (NuGet)" table.

## Design decisions (final)
- New `src/Squill.Data.ClickHouse/Squill.Data.ClickHouse.csproj` (references `Squill.Data`, `PackageReference ClickHouse.Client` - version 7.14.0 in `Directory.Packages.props` and a row in `docs/architecture.md`), `tests/Squill.Data.ClickHouse.Tests`; both added to `Squill.slnx` and `Squill.Windows.slnx`.
- `ClickHouseDatabaseConnection : IDatabaseConnection` (public sealed, XML doc) with `static ValueTask<ClickHouseDatabaseConnection> OpenAsync(ConnectionProfile profile, string? password, CancellationToken ct)`: connection string from host, port (default 8123), database (default `default`), user, password; `Protocol=https` when `profile.Tls` is `Require` or `VerifyFull` (TLS not verified against a container: write it).
- Values: `ClickHouseDecimal` -> `decimal` when it fits, else its invariant string; `DateTime` kept; unsigned integers kept as their CLR type; arrays, tuples and maps -> their ClickHouse text form (string); SQL NULL -> `null`. `Columns` report the ClickHouse type name (`GetDataTypeName`).
- Parameters: `@name` is rewritten to ClickHouse's `{name:String}` syntax only when a value is a string; other CLR types use the matching ClickHouse type (`Int64`, `Float64`, `Decimal`, `DateTime64(3)`, `Bool`). Shortcut comment if a type is missing.
- `ListDatabasesAsync`: `SELECT name FROM system.databases WHERE name NOT IN ('system','INFORMATION_SCHEMA','information_schema') ORDER BY name`.
- `ReadSchemaAsync` throws `NotSupportedException` with a `shortcut:` comment (replaced by P22-16).
- Cancel: the token cancels the HTTP request (`ClickHouse.Client` command cancellation); proved by the shared `CancelScenario`.
- `eng/run-docker-tests.ps1`: new `-Engine clickhouse` value (image `docker.io/clickhouse/clickhouse-server:<pinned version>`, pin the version measured in the card), not in `all`.

## Out of scope
- Dialect enum, provider registration, editor tile (P22-17a, P22-19), schema reading (P22-16), SQL dialect (P22-18), TLS proof, native protocol (port 9000).

## Tasks
- [x] Tests first: unit tests for the value conversion and the parameter rewrite (no server); Docker-gated `ClickHouseConnectionTests` (connect, `ServerVersion`, typed select over the types above, NULL, a 100,000-row `system.numbers` stream read in batches, `ListDatabasesAsync`, a bad password gives the server message), and the shared `CancelScenario` and `MultiResultScenario` linked from `tests/Shared` (multi-result: ClickHouse returns one result per statement; assert one).
- [x] Implement; XML doc on every public member, one-line summary on internal types.
- [x] Run `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse`; a skipped Docker test is never reported as verified.
- [x] AOT: the package is not in a head yet; check it with the probe command of recipe 4 (`dotnet publish` of the probe after pointing it at the new project, or a one-off console in `tools/` not committed): zero IL2xxx / IL3xxx from SQuilL code. Record the warnings.
- [x] Recipe 2 acceptance; remove the container, `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)); Docker tests pass for real.

## Notes (as built)
- Docker run: `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` -> 20 tests, 0 skipped, 0 failed, on image `docker.io/clickhouse/clickhouse-server:26.11` (pulled and used; the probe measured 26.11.3.10 and `latest` of 2026-11-26, a later 26.11 patch answered `26.11.16.15`). Container removed by the script.
- AOT (one-off console in `tools/`, deleted, not committed): publish `win-x64` gives only the package's `IL2104` and `IL3053` for `ClickHouse.Client` 7.14.0, none from SQuilL code; the exe connected with a password, ran a typed query with a `@p` parameter and `ListDatabasesAsync`, printed `OK`.
- `ClickHouse.Client` 7.14.0 restored; version kept.
- Parameters: every `@name` that has a parameter is rewritten to `{name:Type}` (not only strings); the driver itself also substitutes `@name` inside a string literal when a parameter of that name exists (measured), so a literal `'@p'` next to a parameter `p` is not safe. Types without a mapping are sent as text (`shortcut:` comment).
- `ColumnInfo.ClrType` of a `Decimal` column is `decimal` although an out-of-range value arrives as text. Decimal columns report `Decimal64(3)` style names (the server's, not `Decimal(18, 3)`).
- Not verified: TLS (`Protocol=https`) against a server; `TlsCaFile`, client certificates and `TlsServerName` are ignored (`shortcut:` comment); the profile dialect in the tests is a placeholder (`MySql`) until P22-17a.
- `ReadSchemaAsync` throws `NotSupportedException` until P22-16.

## Risks
- `ClickHouse.Client` may have a newer version than 7.14.0: keep 7.14.0 (measured) unless it does not restore; record the version used.

## Suggested commit message
Add the ClickHouse connection with typed streaming and cancel
