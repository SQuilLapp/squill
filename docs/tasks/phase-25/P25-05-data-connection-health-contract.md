# P25-05 - Data: a connection-health contract, with PostgreSQL, SQLite and ClickHouse

Status: todo
Depends on: P25-01

## Goal
Presentation needs to tell "the connection is gone" apart from "the statement failed" (syntax error, constraint violation, timeout), engine by engine, from the provider exceptions. Add one small contract in `Squill.Data`, implement it for PostgreSQL, SQLite and ClickHouse here, and for the other engines in P25-06.

Measured exceptions after a server-side kill ([investigation](investigation.md) section 4): Npgsql `NpgsqlException: Exception while reading from stream` (inner `EndOfStreamException` / `IOException`), then `InvalidOperationException: Connection is not open`; ClickHouse (HTTP) fails the request with `HttpRequestException` while the server is down and works again afterwards.

## Design decisions (final)
- `src/Squill.Data/IConnectionHealth.cs` (public), implemented by the provider connections (optional, like `IPlanReader`):
  - `bool IsBroken { get; }`: the driver already knows the connection is unusable (never throws).
  - `bool IsConnectionLost(Exception error)`: the error means the connection (or the server) is gone; `false` for statement errors, cancellation and command timeouts.
  - `ValueTask<bool> PingAsync(TimeSpan timeout, CancellationToken ct)`: one cheap round trip (`SELECT 1` or the driver's ping); `false` on any failure but `OperationCanceledException` from `ct`; never throws otherwise.
- `src/Squill.Data/ConnectionLostException.cs` (public sealed, `Exception`): what Presentation throws for an operation attempted on a session known to be lost (P25-08). Message from the caller, inner = the provider error.
- `src/Squill.Data/ConnectionHealth.cs` (public static): `IsLost(IDatabaseConnection connection, Exception error)` = `error is ConnectionLostException || connection is IConnectionHealth h && (h.IsBroken || h.IsConnectionLost(error))`; walks `InnerException` and `AggregateException`.
- PostgreSQL: `IsBroken` = `connection.State != ConnectionState.Open` (Npgsql closes a broken connection); lost = `PostgresException` with `SqlState` `57P01`, `57P02`, `57P03`, `57P05` (idle_session_timeout), `25P03` (idle_in_transaction_session_timeout), class `08`; `NpgsqlException` (not `PostgresException`) whose inner chain holds `IOException`, `SocketException` or `EndOfStreamException`; `InvalidOperationException` while `IsBroken`. Not lost: `NpgsqlException` with inner `TimeoutException` (command timeout), `OperationCanceledException`.
- SQLite: `IsBroken` = `false` unless the handle is gone; lost = `SqliteException` primary code `SQLITE_IOERR` (10), `SQLITE_CANTOPEN` (14), extended `SQLITE_READONLY_DBMOVED` (1032).
- ClickHouse: `IsBroken` = `false` (one HTTP request per call); lost = `HttpRequestException` or an inner `SocketException` / `IOException`.
- No reflection; exception types matched by type and documented codes only, never by message text.

## Out of scope
- MySQL / MariaDB, SQL Server, Oracle, Informix (P25-06). Using the contract (P25-08).

## Tasks
- [ ] Tests first. `tests/Squill.Data.Tests/ConnectionHealthTests.cs`: `IsLost` walks inner and aggregate exceptions, `ConnectionLostException` is always lost, a connection without the interface is never lost. Unit tests per engine with constructed exceptions where the driver allows it (`PostgresException` has a public constructor taking a `SqlState`; `SqliteException(message, code, extended)`). Container tests (`tests/Squill.Data.Postgres.Tests/ConnectionHealthDockerTests.cs`): kill the backend, the next statement's exception is lost, `IsBroken` becomes true, `PingAsync` returns false within its timeout; a syntax error and a `statement_timeout` / command timeout are **not** lost; `PingAsync` on a healthy connection is true. ClickHouse container test (`-Engine clickhouse`): stop the server, the error is lost; start it, `PingAsync` is true again. SQLite: a database file on a folder that is deleted while closed then reopened gives `CANTOPEN` (lost). See them fail.
- [ ] Implement.
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres` and `-Engine clickhouse`.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green, both container runs green, AOT: `rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia` baseline only (the providers are trimmed into the heads).

## Suggested commit message
Add a connection-health contract and classify lost connections for PostgreSQL, SQLite and ClickHouse
