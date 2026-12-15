# P25-08 - Presentation: a session knows its connection was lost, and what that means for the transaction, edits and timers

Status: todo
Depends on: P25-05, P25-06, P25-07

## Goal
Turn "every statement fails with a driver message" into one clear state: the session is **Lost**. Once lost, no operation is sent to the dead connection, the user sees why, the open transaction is reported as rolled back by the server, pending grid edits are kept for later, polling stops, and Disconnect / close tab always work (today they are refused forever when a rollback fails, [investigation](investigation.md) section 2, cause 4).

## Design decisions (final)
- `ConnectionSession.State` (observable, new enum `SessionConnectionState { Connected, Lost, Reconnecting }`), `LostReason` (string), `LostAt`. `ConnectionSession` becomes an `ObservableObject` (it is not one today) or exposes `StateChanged`; changes are raised on the UI dispatcher.
- `ConnectionSession.ReportFailure(Exception error)`: when `ConnectionHealth.IsLost(Connection, error)` (P25-05), sets `Lost` (once) and returns `true`. Called from every catch block that catches a database error on a session path (the "caught today" list of investigation section 5 and the paths fixed by P25-07): statement run, plan, grid commit, designer apply, rename, drop, refresh, compare, security, monitor read, auto-refresh, dump / restore start, diagram refresh. One test per family (run, grid commit, designer, explorer refresh, monitor) is enough; the rest is checked by a grep listed in the Done notes.
- While `Lost`: `ConnectionSession.ThrowIfLost()` at the start of `RefreshSchemaAsync`, `OpenDatabaseAsync`, `QueryTabViewModel` run / explain, `EditCommitter`, `SqlRunner.BeginScopeAsync` throws `ConnectionLostException(UiText.Get("session.lost.message"))`, shown like any failure; nothing reaches the driver.
- Transaction on loss: every engine rolls back an open transaction when its session dies. `SessionTransaction.ConnectionLost()` closes the local state (`State = None`, journal cleared) and raises `ExternallyEnded` with `UiText.FormatPlural("tx.lostByConnection", pendingCount)` ("The connection was lost: the server rolled back the open transaction and its {0} pending statement(s)."). `TransactionPrompt.ResolveAsync` on a `Lost` session returns `true` without asking (nothing left to commit), so Disconnect, close tab and exit never block. `SessionTransaction.DisposeAsync` sends no rollback on a lost session.
- Pending grid edits: kept in the grid (client-side change set); `ResultEditorViewModel.CanCommit` is false while the session is `Lost`, with the reason `results.commitBlocked.lost` ("The connection was lost. Reconnect, then save again."). After a reconnect (P25-09) the same edits can be saved; the commit re-reads nothing, so an edit made against rows changed meanwhile may hit 0 rows: the existing "row not found" issue reports it.
- Polling: `SessionsMonitorViewModel` and query auto-refresh stop on `Lost` (they already stop on error; add an explicit test) and show `session.lost.short`; they do not restart by themselves after a reconnect (the user resumes).
- Derived sessions (other databases of the same server) share the server: when the root is lost, `OpenedDatabases` are marked lost too.
- Texts (both catalogs): `session.lost.message` EN "The connection to {0} was lost ({1})." FR "La connexion à {0} a été perdue ({1}).", `session.lost.short` EN "Connection lost" FR "Connexion perdue", `tx.lostByConnection` (plural forms as the existing `tx.instructions`), `results.commitBlocked.lost`.

## Out of scope
- Reconnecting (P25-09), keep-alive (P25-11), head UI (P25-12, P25-13: until then the state shows through the existing error texts).

## Tasks
- [ ] Tests first with `FlakyProvider` (P25-07) implementing `IConnectionHealth`: after `Lose()`, the first run fails and sets `Lost`; the second run does not call the connection and shows `session.lost.message`; a syntax-style failure (exception the fake classifies as not lost) leaves `Connected`; with a manual transaction and 3 pending statements, loss closes the transaction, raises `ExternallyEnded` with the plural text, and Disconnect then closes the session without a question; pending grid edits survive and `CanCommit` is false; monitor and auto-refresh stop; a derived session is lost with its root. See them fail.
- [ ] Implement; grep the `ReportFailure` call sites.
- [ ] Container check through the existing flow tests: add one `QueryFlowTests`-style test per engine project (PostgreSQL, MySQL (+ `-Engine mariadb`), SQL Server in a transaction) that kills the session server-side and asserts `Lost`, the transaction message and a working Disconnect.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres|mysql|mariadb|sqlserver` green.

## Risks
- SQL Server outside a transaction recovers by itself: it must not be marked lost when the driver reconnected (only a classified failure marks it).
- Marking lost from a background thread: always marshal to the UI dispatcher before raising.

## Suggested commit message
Track a lost connection per session: stop sending to it, report the rolled-back transaction, keep grid edits, never block disconnect
