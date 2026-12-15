# P25-01 - Data: the server version is read once at open and never throws

Status: todo
Depends on: none

## Goal
Stop the crash the owner sees. Once a driver has marked its connection closed or broken (server idle timeout, NAT, killed session), `IDatabaseConnection.ServerVersion` throws `InvalidOperationException` on PostgreSQL, MySQL / MariaDB and SQL Server, and both status bars read it on every property change of the active tab: the first operation after the drop ends the process ([investigation](investigation.md) section 2, cause 1, with the stack trace). Make `ServerVersion` a plain value captured when the connection opens, and make every MySQL "is it MariaDB" check use that value.

Exists today (checked at `9fac241`):
- `PostgresDatabaseConnection.cs:14` `connection.PostgreSqlVersion.ToString()`, `MySqlDatabaseConnection.cs:14` and `SqlServerDatabaseConnection.cs:14` `connection.ServerVersion`, `ClickHouseDatabaseConnection.cs:64` `_connection.ServerVersion`, `SqliteDatabaseConnection.cs:14`; Oracle and Informix already store a string.
- `MySqlPlanReader.IsMariaDb(MySqlConnection)` (`MySqlPlanReader.cs:38`) and the version check `:32`, `MySqlSchemaReader.cs:71`, `MySqlDatabaseConnection.ProbeAsync:104` read `connection.ServerVersion` live.
- Readers of `IDatabaseConnection.ServerVersion` in UI paths: `src/Squill.App.WinUI/Views/StatusBar.cs:220`, `src/Squill.App.Avalonia/Views/StatusBar.axaml.cs:145`, `WorkspaceViewModel.cs:115`, `PlanTabViewModel.cs:59`, `SecurityViewModel.cs:297`, `SchemaCompareViewModel.cs:427/430`, `DumpDialogViewModel.cs:202`, `SchemaDumpWriter.cs:107`.

## Design decisions (final)
- Each provider reads the version string right after `OpenAsync` succeeds and passes it to the connection constructor; `ServerVersion` returns that field (an `init`-only string, never a driver call). Same text as today (no format change: `PostgreSqlVersion.ToString()` for PostgreSQL, `ServerVersion` for the others).
- MySQL: `MySqlDatabaseConnection` gets `bool IsMariaDb` computed once from the captured version (or `profile.MariaDb`, whichever says MariaDB). `MySqlPlanReader` and `MySqlSchemaReader` take the captured version / flag as a parameter instead of reading the connection. `ProbeAsync` uses the flag.
- `IDatabaseConnection.ServerVersion` XML doc gains: "Read once when the connection opened; never throws, also after the connection was lost."
- No change in the heads or Presentation in this card (they become safe because the property is safe).

## Out of scope
- Catching the other exceptions (P25-07), the last-resort handlers (P25-03, P25-04), the connection state (P25-08).

## Tasks
- [ ] Tests first. Container tests (`SQUILL_DOCKER_TESTS=1`), one per engine in its existing test project (`tests/Squill.Data.Postgres.Tests`, `...MySql.Tests` (also run with `-Engine mariadb`), `...SqlServer.Tests`): open a connection, remember `ServerVersion`, kill the session server-side from a second connection (`pg_terminate_backend(<pid>)`, `KILL <connection_id()>`, `KILL <@@SPID>` for SQL Server inside an open `BEGIN TRANSACTION` so SqlClient cannot recover), run one statement (expect a provider exception), then `ServerVersion` returns the remembered text without throwing. MySQL / MariaDB: after the kill, `ProbeAsync` does not throw `InvalidOperationException` from the version check (it may still throw the provider's connection error: P25-06 handles that). See them fail.
- [ ] Implement in the five providers; adapt `MySqlPlanReader` / `MySqlSchemaReader` signatures and their existing tests.
- [ ] Grep: no `connection.ServerVersion` / `PostgreSqlVersion` read outside the provider `OpenAsync` methods and the connection constructors.
- [ ] Run the container suites: `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres`, `-Engine mysql`, `-Engine mariadb`, `-Engine sqlserver` (a skipped Docker test is never reported as verified).

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green, the four container runs green.
- Head check (no head code changes, but this is the owner's crash): publish the Avalonia head (`rtk dotnet publish src/Squill.App.Avalonia -c Release -r win-x64 -o <scratch>`), connect to a container PostgreSQL profile (trust auth or `Ask` password), kill the backend, run `select 1`: the app stays alive and shows the driver error in the result pane. Record the outcome in the Done notes (the explorer Refresh still crashes until P25-07: expected).

## Risks
- MariaDB's version string is also used to pick `EXPLAIN` syntax and the minimum `ANALYZE` version: the captured text must be the same string the driver returned at open.

## Suggested commit message
Read the server version once at open so a lost connection no longer crashes the status bar
