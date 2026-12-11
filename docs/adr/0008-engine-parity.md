# ADR 0008 - Engine parity (SQLite, PostgreSQL, MySQL, SQL Server)

- Status: accepted
- Date: 2026-11-05

## Context
Before phase 11 only SQLite had been exercised end to end. The three server engines were verified by Native AOT publish and startup only ([AOT driver report](../poc/aot-drivers.md)); their DML, schema reading, designer and editor features had never run against a real server. Phase 11 (cards P11-01 to P11-40, [task index](../tasks/README.md)) brings the four engines to the same feature level and proves it against real servers. The per-engine evidence is in the four reports of [docs/verification/](../verification/sqlite.md): [SQLite](../verification/sqlite.md), [PostgreSQL](../verification/postgres.md), [MySQL](../verification/mysql.md), [SQL Server](../verification/sqlserver.md).

## Decisions
- **Podman runner and CI containers.** `eng/run-docker-tests.ps1` runs the Docker-gated tests (Testcontainers) on a developer machine with Podman and no Docker (`-Engine`, `-Filter`, `-Keep` to leave a container for hand checks); CI runs the same tests on Linux with real Docker. Prerequisites and troubleshooting: [docs/testing.md](../testing.md).
- **Connection options.** `ConnectionProfile` gets `TlsMode` (`Default`, `Disable`, `Require`, `VerifyFull`), `TrustServerCertificate`, connect and command timeouts. Defaults keep older profile files loading unchanged. Each provider maps them to its driver; cancel and timeout are proven on every engine.
- **Multiple result sets and server messages.** `IResultReader` exposes `NextResultAsync` and `Messages`; a statement that returns several sets shows one result tab per set plus a Messages tab (`PRINT`, `RAISE NOTICE`, MySQL notes). `GO` lines of a SQL Server script are batch separators and are not sent.
- **Schema objects.** `SchemaSnapshot` carries routines (functions, procedures), triggers, view definitions and PostgreSQL materialized views; the explorer lists them and opens a definition script. SQLite has triggers and views but no routines.
- **Database listing.** `IDatabaseConnection.ListDatabasesAsync` lists the databases of a server (SQLite: the one file); a connection can browse another database without `USE`. For MySQL a database is a schema.
- **Column type policy.** Every type is read and shown, and written back where editable; values the AOT-safe drivers cannot map show as `<unsupported ...>` and are read-only. The full table is [docs/column-types.md](../column-types.md).
- **Bugs found by the real servers** (each fixed with a regression test): rows-affected text for DML (all engines), SQLite cancel blocking the UI thread, PostgreSQL `@name` parameters, mixed-case and quoted identifier completion on PostgreSQL, bracket and backtick quoting in completion.
- **Terminal and SSH.** The terminal launches the native client per engine (`psql`, `mysql`, `sqlcmd`, `sqlite3`) with the password passed through the environment only; SSH tunnels are tested against real servers behind a jump host (P11-35).

## Support matrix
Source: the automated sections of the four verification reports. `full` = covered by tests that ran against the engine (server engines: a real container) through the view models. The manual window checklists are **not done yet**, so nothing below has been checked by hand in a window.

| Feature | SQLite | PostgreSQL | MySQL | SQL Server | MariaDB 11.4 | Oracle 23ai |
|---|---|---|---|---|---|---|
| Connect, TLS options, timeouts, cancel | full (TLS n/a) | full | full | full | full (verify-full not run: the container has no TLS, [P21-98](../tasks/phase-21/P21-98-mariadb-corpus-and-tls-tests.md)) | full (TCPS descriptor unit-tested, not run against a TLS listener; `DBMS_SESSION.SLEEP` cannot be cancelled: the bridge is killed, [P21-100](../tasks/phase-21/P21-100-oracle-session-after-killed-bridge.md)) |
| Run statements, run under caret, parameters | full (`:name`; `?` refused) | full (`@name`; `$1` refused) | full (`@name`; `?` refused) | full (`@name`) | full (`@name`; `?` refused) | full (`:name`) |
| Several result sets and messages | partial (one set per statement) | full | full | full | full | full (implicit results, `DBMS_OUTPUT`) |
| Result grid, 100,000 rows, CSV and JSON export | full | full | full | full | full | partial (100,000 rows tested; export not run on Oracle) |
| Grid editing and commit | full | full | partial (no transaction on engines without them) | full (identity read-back through `OUTPUT`) | partial (as MySQL) | full (generated key read-back) |
| Table designer: create | full | full | full | full | full | full |
| Table designer: alter | full (by table rebuild) | full | partial (DDL cannot be rolled back) | partial (adding an identity to a column is refused) | partial (DDL cannot be rolled back) | partial (DDL commits implicitly) |
| ER diagram | full | full | full | full | full | full |
| Explorer: tables, views, indexes, foreign keys | full | full | full | full | full | full |
| Routines | no (SQLite has none) | full | full | full | full | full |
| Triggers and view definitions | full | full | full | full | full | full |
| Materialized views | no (none in SQLite) | full | no (none in MySQL) | no (not listed apart) | no (none in MariaDB) | no (not listed apart) |
| Browse other databases | partial (a file is one database) | full | full | full | full | full (a schema is a database) |
| Completion, hover, diagnostics, formatter | full | full | full | full | partial (JSON arrow operators, [P21-98](../tasks/phase-21/P21-98-mariadb-corpus-and-tls-tests.md)) | partial (no `CONNECT BY`, no `DATE '...'` literal in the parser) |
| Column types read and written | full | partial (enum and interval with months unreadable, see column types) | full | full (`rowversion` read-only) | full (integer display width and quoted defaults handled) | full |
| Native terminal client | full (`sqlite3`) | full (`psql`) | full (`mysql`) | full (`sqlcmd`) | not verified | full (`sqlplus`, not installed on the verification machine) |
| SSH tunnel | n/a | full (jump host test) | see [P11-35](../tasks/phase-11/P11-35-ssh-tunnel-containers.md) | see [P11-35](../tasks/phase-11/P11-35-ssh-tunnel-containers.md) | not verified | not verified |
| Manual check in the WinUI window | pending | pending | pending | pending | pending | agent drive done, owner checklist pending |

Oracle ([P21-08](../tasks/phase-21/P21-08-oracle-plan-terminal-tls.md)): estimated plans (`EXPLAIN PLAN` + `PLAN_TABLE`) and actual plans (`V$SQL_PLAN_STATISTICS_ALL`, needs `SELECT_CATALOG_ROLE`) run through the shared plan scenario; the terminal tab starts `sqlplus -L` with the password typed by the user (a wallet profile signs in with `/@` and `TNS_ADMIN`); `Require` / `VerifyFull` connect over TCPS (unit-tested descriptor, not run against a TCPS listener). The Oracle column was filled by [P21-09](../tasks/phase-21/P21-09-oracle-verification-and-docs.md) from [docs/verification/oracle.md](../verification/oracle.md).

Informix ([P21-106](../tasks/phase-21/P21-106-informix-provider-registration.md), driver choice in [docs/poc/informix-driver.md](../poc/informix-driver.md)): not a column of the matrix yet, because the feature-by-feature verification was not run. What ran against `informix-developer-database` (15.0.1, DRDA port 9089): the layer and provider tests (`-Engine informix`), connect, explorer (tables read from the system catalogue), `select`, grid, cancel and a SQL error in the published WinUI exe. Not supported or not verified: grid editing, designer DDL, execution plans, the transactions screen (savepoints untested on Informix), the `dbaccess` terminal, Linux and macOS (the `clidriver` shipped is Windows x64), and the server needs a DRDA listener.

ClickHouse ([P22-17c](../tasks/phase-22/P22-17c-clickhouse-query-flow-and-parity.md)): a read-only engine, not a column of the matrix. What ran against `clickhouse/clickhouse-server:26.11` (`eng/run-docker-tests.ps1 -Engine clickhouse`, 38 tests): connect, schema reading, dialect, the whole query tab flow through the real view-models (create and insert as user statements, `3 rows affected` for an insert of 3 rows, run under the cursor, failing script, `@` parameters, 100,000 rows and export, cancel, completion) and cancel at the data level. The affected-row count comes from the server's `X-ClickHouse-Summary` (`written_rows`, `ClickHouseCommand.QueryStats`), because `DbDataReader.RecordsAffected` stays 0 in ClickHouse.Client 7.14.0; write statements also send `wait_end_of_query=1`, selects never do (it would buffer the result). Not supported: grid editing, the designer and every DDL from the UI, transactions and manual mode, schema and data compare, plans, terminal, import, security, drop tables (all refused with "ClickHouse connections are read-only in SQuilL"), and `SELECT ... FORMAT <name>` until [P22-24](../tasks/phase-22/P22-24-sql-clickhouse-parser-constructs.md). Not verified: TLS, SSH tunnel, Linux and macOS.

MariaDB 11.4 column ([P21-01](../tasks/phase-21/P21-01-mariadb-container-verification.md), [P21-02](../tasks/phase-21/P21-02-mariadb-plan-and-transactions.md)): the MySQL suites run unchanged on a `mariadb:11.4` container (`eng/run-docker-tests.ps1 -Engine mariadb`). Execution plans work in both modes (`EXPLAIN FORMAT=JSON`, `ANALYZE FORMAT=JSON`, parsed by `MariaDbPlanParser`; MariaDB gives no cost on a single-row lookup and the cost of a table is not cumulative). The transaction probe reads `@@in_transaction` (MySQL stays unknown). Blocked statement text of the activity monitor is still wrong ([P21-97](../tasks/phase-21/P21-97-mariadb-activity-statement-text.md)).

## Not supported
Sequences, user-defined types, synonyms, events (MySQL), spatial types, Windows authentication (SQL Server), Azure SQL. Oracle runs through a bridge process ([docs/poc/oracle-bridge.md](../poc/oracle-bridge.md)) and needs the .NET runtime; its own gaps are in the matrix.

## Avalonia head
Still on AvaloniaEdit as its editor, see [ADR 0002](0002-editor-and-terminal-components.md). Phase 11 added the same features to both heads (connection options, result tabs, explorer objects), but the checklists give Avalonia only a smoke pass and **nothing of it has been driven by hand yet**.

## Consequences
- The four engines share one tested feature set; a regression in a shared layer shows in four container suites.
- Container tests need Podman or Docker, and about 4 GB of VM memory for SQL Server.

## Open items
- The manual checklists in section 3 of [sqlite.md](../verification/sqlite.md), [postgres.md](../verification/postgres.md), [mysql.md](../verification/mysql.md) and [sqlserver.md](../verification/sqlserver.md) are unticked: the owner does them in the WinUI window (Avalonia smoke rows included). Cards P11-36 to P11-39 stay "automated done, manual pending" until then.
- Any row that fails there becomes a card `P11-41` onwards. None had been created when this ADR was written.
- Limitations carried over: PostgreSQL enum and interval-with-months cells are not readable under the AOT-safe data source; MySQL DDL cannot be rolled back; the SQL Server designer cannot add an identity to an existing column.
