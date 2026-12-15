# Phase 25 investigation - connections lost after idle time crash the app

Owner report (2026-12-15): "after some idle time the connections to the databases seem to be closed, and the slightest operation then crashes the app". Investigated on `main` at `9fac241`. Shared reference for every P25 card.

## 1. What happens on the server and network side

- Each session holds **one dedicated, long-lived connection** for its whole life (`SessionManager.OpenAsync`, `src/Squill.Presentation/Sessions/SessionManager.cs:56`; `ConnectionSession.Connection` is get-only, `ConnectionSession.cs:53`). Nothing ever sends traffic on it while the user is idle.
- Nothing keeps it alive: no `KeepAlive` / `TcpKeepAlive` in the Npgsql builder (`PostgresDatabaseProvider.cs:19-28`), no `Keepalive` in the MySqlConnector builder (`MySqlDatabaseProvider.cs:19`), SqlClient defaults only (`SqlServerDatabaseProvider.cs:20`), no `KeepAliveInterval` on the SSH.NET client (`SshNetTunnelFactory.cs:52`, SSH.NET default: off). The forwarder of `ProxyTunnelFactory` has none either.
- So any of these closes the socket silently while SQuilL is idle: server idle timeouts (`idle_session_timeout` / `idle_in_transaction_session_timeout` on PostgreSQL, `wait_timeout` = 8 h by default on MySQL / MariaDB, cloud proxies such as Azure SQL gateway, RDS Proxy, PgBouncer `server_idle_timeout`), NAT and firewall tables that forget idle flows (often 5 to 30 min, home routers and corporate firewalls), an SSH server's `ClientAliveInterval` / a bastion dropping the tunnel, a VPN reconnect, a laptop sleep, a server restart or failover, a DBA killing the session.
- The driver only notices on the next command. Measured (section 4): Npgsql then throws `NpgsqlException: Exception while reading from stream` and the connection is **closed for good** (`Connection is not open`); MySqlConnector throws `MySqlException: Failed to read the result set.` and the connection stays **Broken** (`Connection must be Open; current state is Broken`); SqlClient **reconnects transparently** outside a transaction (idle connection resiliency, `ConnectRetryCount` default 1) but inside a transaction reports "the connection is broken and recovery is not possible" and closes; ClickHouse is HTTP (a request per call) and recovers by itself after a server restart. SQLite is a local file (no network); not reproduced.
- There is **no liveness check, keep-alive, reconnect or retry** anywhere outside the Oracle bridge (`OracleDatabaseConnection.cs:19-31` reopens a bridge process killed by a cancel, once, and asks to run again; it does not react to a server-side drop). Informix has no broken-connection detection (`OdbcConnection` tracks only `InTransaction`). A session stays dead until the user disconnects and connects again.

## 2. Why the app dies (root causes, in order of impact)

1. **`IDatabaseConnection.ServerVersion` throws on a closed connection, and both status bars read it on every refresh.** `PostgresDatabaseConnection.cs:14` (`connection.PostgreSqlVersion`), `MySqlDatabaseConnection.cs:14` and `SqlServerDatabaseConnection.cs:14` (`connection.ServerVersion`) all throw `InvalidOperationException` once the driver has marked the connection closed or broken. `StatusBar.Refresh` reads `workspace.ShownSession?.Connection.ServerVersion` (WinUI `src/Squill.App.WinUI/Views/StatusBar.cs:220`, Avalonia `src/Squill.App.Avalonia/Views/StatusBar.axaml.cs:145`) and runs on **every property change of the active tab and of its transaction** (`StatusBar.cs:180`, `OnTabChanged`). So the first database operation after the drop fails (the driver marks the connection dead), the next property change (`IsRunning`, `StatusText`, `SessionTransaction.RaiseDerived`) runs `Refresh`, and the process ends. Stack trace of the real crash (Avalonia, published AOT exe, `.NET Runtime` event log):
   ```
   System.InvalidOperationException: Connection is not open
      at Npgsql.NpgsqlConnection.CheckOpenAndRunInTemporaryScope[T](Func`2)
      at Squill.Data.Postgres.PostgresDatabaseConnection.get_ServerVersion()
      at Squill.App.Avalonia.Views.StatusBar.Refresh()
      at Squill.Presentation.Query.QueryTabViewModel.NotifyTransactionCommands()
      at Squill.Presentation.Sessions.SessionTransaction.RaiseDerived()
      at Squill.Presentation.Query.QueryTabViewModel.<ExecuteAsync>d__175.MoveNext()
      at CommunityToolkit.Mvvm.Input.AsyncRelayCommand.<AwaitAndThrowIfFailed>d__40.MoveNext()
      at Avalonia.Threading.Dispatcher.ExecuteJob(DispatcherOperation)
   ```
   This is the "slightest operation": running `select 1`, opening a table, refreshing the explorer. Other `ServerVersion` readers with the same flaw: `MySqlPlanReader.IsMariaDb` (`MySqlPlanReader.cs:38`, called by `MySqlDatabaseConnection.ProbeAsync:104`, which is why MySQL and MariaDB crash in the transaction case), `MySqlSchemaReader.cs:71`, `WorkspaceViewModel.cs:115` (home recent cards), `PlanTabViewModel.cs:59`, `SecurityViewModel.cs:297`, `SchemaCompareViewModel.cs:427/430`, `DumpDialogViewModel.cs:202`, `SchemaDumpWriter.cs:107`.
2. **No last-resort handler keeps the process alive.** WinUI: `App.xaml.cs:38` only writes the crash log and never sets `e.Handled`; worse, an exception rethrown on the `DispatcherQueue` synchronization context (the `async void AwaitAndThrowIfFailed` of `AsyncRelayCommand`, or a `PropertyChanged` handler run from an awaited continuation) does **not** reach `Application.UnhandledException` at all: the process ends with the stowed exception `0xC000027B` (event log: `CoreMessagingXP.dll`, P7 `80131509` = `COR_E_INVALIDOPERATION`) and `crash.log` stays empty. That is why the owner's `%APPDATA%\SQuilL\logs\crash.log` only holds two old unrelated entries. Avalonia: `Program.cs` / `App.axaml.cs` install **no** handler (`Dispatcher.UIThread.UnhandledException`, `AppDomain`, `TaskScheduler`): the runtime fails fast (`0xC0000409`) and nothing is logged by SQuilL.
3. **Some database paths have no catch, so the provider exception escapes a `[RelayCommand]`** (CommunityToolkit.Mvvm 8.4.2 `AsyncRelayCommand.Execute` rethrows on the UI context): `ExplorerTreeViewModel.RefreshAsync` (`ExplorerTreeViewModel.cs:268-276`, explorer Refresh button), `RefreshDatabaseAsync` (`:301-307`, database node context menu), `ExplorerFilterViewModel.RefreshAsync` (`ExplorerFilterViewModel.cs:49-59`, filter popup Refresh), `SessionsMonitorViewModel.ActAsync` (`:671-681`, catch filter misses provider exceptions on Cancel / Terminate), and every path where a catch block itself awaits `SessionTransaction.ResyncAsync` -> `MySqlDatabaseConnection.ProbeAsync` (no catch, `:102-108`): `QueryTabViewModel.cs:619/627/636`, `StatementScope.FailAsync:76`, `ImportRunner.cs:157/163`. Fire-and-forget `_ = ...` callers (`WorkspaceViewModel.cs:143` open table, `ImportWizardWindow` / `TestDataWindow` `_ = NextCommand.ExecuteAsync` / `_ = Generate()`) lose such exceptions silently instead. The full audit table is in section 5.
4. **A lost connection with an open transaction locks the session.** `SessionTransaction.CommitAsync` / `RollbackAsync` fail and the state stays `Open` (`SessionTransaction.cs:227-263`); `TransactionPrompt.ResolveAsync` then returns `false` on a failed rollback (`TransactionPrompt.cs:96-100`), so **Disconnect and closing the last tab of the session are refused forever** (measured: "sessions left=1 tx=Open"). The only way out is to quit the app.

## 3. Reproduction method

- Containers started for this investigation only (Podman, images already local): `postgres:17-alpine` (`55432`, and a trust-auth one on `55433` for the head drives), `mysql:8.4` (`53306`), `mariadb:11.4` (`53307`), `mcr.microsoft.com/mssql/server:2022-latest` (`51433`), `clickhouse/clickhouse-server:26.11` (`58123`); throw-away credentials of `eng/run-docker-tests.ps1`. Removed afterwards.
- Server-side kill: PostgreSQL `pg_terminate_backend` on every client backend; MySQL / MariaDB `KILL <id>` for every `root` connection not from `localhost` (the `podman exec` clients are on the socket; killing them first aborts the kill script); SQL Server `KILL <spid>` for every user session but the killer's; "restart" = `podman restart <container>` (also the ClickHouse case).
- **Headless harness** (scratch console, not committed): the real `AppComposition.Create` with the real providers, `FakeDialogService` linked from `tests/Squill.Presentation.Tests`, `StubSqlEditor`, and a single-threaded `SynchronizationContext` that records what a UI dispatcher would receive as an unhandled exception. Commands are invoked through `ICommand.Execute`, the path the heads use. "CRASH" below = an exception reached that context (the heads end the process there, see the drives). The harness has no status bar, so it does **not** see root cause 1: every "no crash" row of the networked engines also dies in the heads.
- **Head drives** (published Native AOT exes, own `-o` folders, scratch `SQUILL_DATA_DIR`, profile `sq25-pg` on the trust-auth PostgreSQL, `tools/visual/Drive-Window.ps1`): connect, kill the backend, then one operation.

## 4. Results

### Head drives (PostgreSQL, published AOT exes)

| Head | Operation after the kill | Outcome |
|---|---|---|
| WinUI | `select 1` + Ctrl+Enter | **process ended**, `0xC000027B` stowed exception (`InvalidOperationException`), no `crash.log` |
| WinUI | explorer Refresh button | **process ended**, `0xC000027B`, no `crash.log` |
| WinUI | type one character (no database call) | alive (the driver does not know yet) |
| Avalonia | `select 1` + Ctrl+Enter | **process ended**, `0xC0000409`, stack above (`StatusBar.Refresh` -> `ServerVersion`) |
| Avalonia | explorer Refresh button | **process ended**, same stack via `ExplorerTreeViewModel.RefreshAsync` -> `RefreshSchemaAsync` -> `RaiseDerived` |

### Headless harness (all engines)

`err` = the failure is shown (result pane or error dialog) and the app would survive without root cause 1; `dead` = every later statement fails; `ok` = works afterwards.

| Operation after the kill | PostgreSQL | MySQL 8.4 | MariaDB 11.4 | SQL Server 2022 | ClickHouse |
|---|---|---|---|---|---|
| Run `select 1` | err, dead | err, dead | err, dead | **ok** (SqlClient reconnects) | n/a |
| Explorer Refresh | **CRASH** (`NpgsqlException`), dead | **CRASH** (`MySqlException`), dead | **CRASH**, dead | ok | n/a |
| Open a table | err, dead | err, dead | err, dead | ok | n/a |
| Edit a cell, Save | err dialog, dead | err dialog, dead | err dialog, dead | ok | n/a |
| Activity monitor read | err in the tab, polling stops | separate connection: works | separate connection: works | err in the tab, polling stops | n/a |
| Designer Apply (add column) | err dialog, dead | err dialog, dead | err dialog, dead | ok | n/a |
| Manual tx open, then Run | err, tx `Failed` | **CRASH** (`ServerVersion` in `ProbeAsync`) | **CRASH** (same) | err "recovery is not possible", dead | n/a |
| Manual tx open, then Commit | err, tx stays `Open` | err, tx stays `Open` | err, tx stays `Open` | err, tx stays `Open` | n/a |
| Manual tx open, then Rollback | err, tx stays `Open` | err, tx stays `Open` | err, tx stays `Open` | err, tx stays `Open` | n/a |
| Manual tx open, then Disconnect (answer Rollback) | **refused** (rollback failed), session stuck | refused, stuck | refused, stuck | refused, stuck | n/a |
| Container restart, then Run | err, dead | err, dead | err, dead | ok | ok |
| Container restart, then Explorer Refresh | **CRASH**, dead | **CRASH**, dead | **CRASH**, dead | ok | ok |

Not run: Oracle (bridge; image too large for this session), Informix (IBM image, licence), SQLite (a local file cannot be dropped by a server), SSH tunnel drop and proxy drop (no SSH server container started), the WinUI / Avalonia drives on MySQL and SQL Server (same status bar code path; the harness shows the driver marks the connection broken / closed in the same cases), explorer "Refresh" on a database node (no database node in the harness tree; same code as the toolbar Refresh), a real idle timeout (simulated by the kill: the driver sees the same closed socket).

## 5. Exception audit (Presentation and heads)

Escapes that crash (kind a = `[RelayCommand]` rethrow on the UI context, c = fire-and-forget, the exception is lost):

| # | Where | Trigger | Kind |
|---|---|---|---|
| 1 | `ExplorerTreeViewModel.RefreshAsync` `:268` | Explorer Refresh button | a |
| 2 | `ExplorerTreeViewModel.RefreshDatabaseAsync` `:301` | database node, Refresh | a |
| 3 | `ExplorerFilterViewModel.RefreshAsync` `:49` | filter popup Refresh | a |
| 4 | `SessionsMonitorViewModel.ActAsync` `:671-681` (filter `ActivityActionFailedException or ArgumentException or NotSupportedException`; `PostgresActivityReader.SignalAsync` `:118-121`, `MySqlActivityReader` `:142`, `SqlServerActivityReader` `:102` open their connection outside the wrapping try) | Monitor, Cancel query / Terminate | a |
| 5 | `QueryTabViewModel.RunStatementAsync` `:619`, `:627`, `:636` -> `ResyncAsync` -> `MySqlDatabaseConnection.ProbeAsync` | Run with a manual transaction open, MySQL / MariaDB | a (also c through `OpenTableOnAsync` / `FollowOnAsync`, `WorkspaceViewModel.cs:815/821`) |
| 6 | `StatementScope.FailAsync` `:76` (documented "never throws") via `SecurityViewModel` `:514`, `DataCompareViewModel` `:578` | Security Apply / Data compare Execute, MySQL / MariaDB, transaction open | a |
| 7 | `ImportRunner.cs:157/163` via `ImportWizardViewModel.RunAsync` `:621` (no catch) and `TestDataViewModel.GenerateAsync` `:205-216` (OCE only) | Import / Test data with a single transaction, MySQL / MariaDB | c |

Caught today (error shown, no crash by themselves): connect, expand a database node (`OpenDatabaseAsync:570`), Run / Run all per statement (`RunStatementAsync:630`), Explain / Analyze, Commit / Rollback / close tab / disconnect / exit through `TransactionPrompt.FinishAsync`, grid commit (`ResultEditorViewModel:254`), designer Apply, rename, drop tables, schema and data compare, security tab loads, monitor polling (`SessionsMonitorViewModel.ReadAsync:263`, stops polling on error), auto-refresh (`QueryTabViewModel.AutoRefresh.cs:161`, stops on failure), dump, restore, diagram refresh, palette run.
