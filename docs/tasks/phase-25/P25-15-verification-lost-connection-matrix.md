# P25-15 - Verification: the lost-connection matrix again, as container tests and head drives

Status: todo
Depends on: P25-14

## Goal
Re-run the whole reproduction matrix of [investigation](investigation.md) section 4 against the finished phase and keep it as an automated container suite, so a regression shows up in `eng/run-docker-tests.ps1`.

## Design decisions (final)
- New test class per engine project, `LostConnectionMatrixTests` (`tests/Squill.Data.Postgres.Tests`, `...MySql.Tests` (also `-Engine mariadb`), `...SqlServer.Tests`, `...ClickHouse.Tests` for the restart rows), built like the existing `QueryFlowTests`: the real provider, `AppComposition`-level view-models with `FakeDialogService` and `StubSqlEditor`, a recording `SynchronizationContext` (the investigation harness: commands through `ICommand.Execute`, an exception reaching the context fails the test). Server-side kill helpers per engine in each fixture (`pg_terminate_backend`, `KILL <id>`, `KILL <spid>`), and a container restart helper.
- One theory row per operation of the matrix: Run, explorer Refresh, database node Refresh, open table, grid edit + Save, monitor read and Cancel / Terminate, designer Apply, manual transaction then Run / Commit / Rollback / Disconnect, container restart then Run / Refresh. Expected for every row: no exception reaches the context; the session is `Lost` (or recovered: SQL Server outside a transaction, ClickHouse); with automatic reconnect on, reads succeed after one reconnect and writes are not retried; Disconnect always works.

## Tasks
- [ ] Write the suites (they are the test; there is no "see it fail" on the finished phase: run them once on `main` at `9fac241` in a scratch worktree-free checkout of the commit only if cheap, otherwise state it in the Done notes).
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres`, `mysql`, `mariadb`, `sqlserver`, `clickhouse`, `ssh` all green.
- [ ] Head drives on both published exes, PostgreSQL and MySQL: kill, then Run, explorer Refresh, grid Save, Disconnect with an open transaction: no crash, banner, Reconnect works. Captures read.
- [ ] Update the investigation's section 4 with a "after phase 25" column; owner checklist (`docs/verification/connection-resilience.md`) left for the owner.

## Acceptance criteria
- Build and tests green as recipe 2, all container runs green, both drives recorded. Not run engines (Oracle, Informix) listed as not verified.

## Suggested commit message
Keep the lost-connection matrix as container tests and verify both heads
