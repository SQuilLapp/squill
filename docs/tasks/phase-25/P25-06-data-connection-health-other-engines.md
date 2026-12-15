# P25-06 - Data: connection health for MySQL / MariaDB, SQL Server, Oracle and Informix

Status: todo
Depends on: P25-05

## Goal
Implement `IConnectionHealth` (P25-05) for the remaining engines, and stop `MySqlDatabaseConnection.ProbeAsync` from throwing a provider error out of the transaction resync (it crashes Run with a manual transaction open, [investigation](investigation.md) section 4).

Measured after a server-side kill: MySqlConnector `MySqlException: Failed to read the result set.` then `InvalidOperationException: Connection must be Open; current state is Broken` (MySQL 8.4 and MariaDB 11.4 alike); SqlClient reconnects transparently outside a transaction, inside one it throws `SqlException` "The connection is broken and recovery is not possible" and the connection is closed (`BeginExecuteReader requires an open and available Connection`); the activity read of a killed SQL Server session reports "Cannot continue the execution because the session is in the kill state" (error 596).

## Design decisions (final)
- MySQL / MariaDB: `IsBroken` = `connection.State is not ConnectionState.Open` (MySqlConnector reports `Broken`); lost = `MySqlException` with `ErrorCode` in `UnableToConnectToHost`, `ServerShutdown` (1053), `ClientInteractionTimeout` (4031, MySQL 8 `wait_timeout`), `ConnectionKilled` (1927, MariaDB) or `QueryInterrupted` only when `IsBroken`, or whose inner chain holds `IOException` / `SocketException` / `EndOfStreamException`; `InvalidOperationException` while `IsBroken`. `PingAsync` = `MySqlConnection.PingAsync` with the timeout. `ProbeAsync` catches `MySqlException` and `InvalidOperationException` and returns `TransactionProbeResult.Unknown` (as PostgreSQL and SQL Server already do).
- SQL Server: keep SqlClient's idle connection resiliency (`ConnectRetryCount` default 1, measured to recover outside a transaction). `IsBroken` = `connection.State != Open`; lost = `SqlException` with `Class >= 20`, or `Number` in 233, 64, 596, 10053, 10054, 10060, -2 only when `IsBroken` (a timeout is otherwise a statement error), or the "recovery is not possible" case (`Class` 20); `InvalidOperationException` while `IsBroken`. `PingAsync` = `SELECT 1`.
- Oracle: `IsBroken` = the bridge client's `IsBroken`; lost = `OracleBridgeException` whose message starts with `ORA-03113`, `ORA-03114`, `ORA-03135`, `ORA-02396`, `ORA-00028` or `ORA-01012` (the bridge forwards the ORA code first; message matching is acceptable here because the bridge protocol carries only text: say so in a comment), or the bridge-exited messages of `BridgeClient`. `PingAsync` = `select 1 from dual` through the bridge.
- Informix: `OdbcConnection` records the SQLSTATE of the last failure; `IsBroken` = it was `08S01`, `08003` or `08007`; lost = an ODBC error with one of these SQLSTATEs or native error -25582 / -908. `PingAsync` = `select 1 from systables where tabid = 1`.

## Out of scope
- Presentation (P25-07, P25-08).

## Tasks
- [ ] Tests first. Container tests in `tests/Squill.Data.MySql.Tests` (also run with `-Engine mariadb`) and `tests/Squill.Data.SqlServer.Tests`, as P25-05 for PostgreSQL: kill the session from a second connection (`KILL <id>`; SQL Server inside `BEGIN TRANSACTION`), the next error is lost, `IsBroken` true, `PingAsync` false; a duplicate-key error and a command timeout are not lost; MySQL / MariaDB `ProbeAsync` after the kill returns `Unknown` without throwing. SQL Server outside a transaction: after the kill, the next statement succeeds (documents the driver's own recovery). Oracle and Informix: unit tests with constructed `OracleBridgeException` messages and a fake ODBC error record; run their container suites only if already available on the machine (`-Engine oracle`, `-Engine informix`; never accept a licence on the owner's behalf), otherwise "not run" in the Done notes. See them fail.
- [ ] Implement.
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine mysql`, `-Engine mariadb`, `-Engine sqlserver`.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, the three container runs green.

## Suggested commit message
Classify lost connections for MySQL, MariaDB, SQL Server, Oracle and Informix, and keep the MySQL transaction probe from throwing
