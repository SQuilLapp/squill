# P25-09 - Presentation: Reconnect a lost session in place, tunnel and secrets included

Status: todo
Depends on: P25-08

## Goal
Today a dead session stays dead until the user disconnects (closing its tabs, designers, monitors) and connects again. Add a `Reconnect` that reopens the same session in place: same `ConnectionSession` object, so every tab, designer, diagram, monitor and pending grid edit keeps working.

Exists today: `SessionManager.OpenAsync` (`SessionManager.cs:29-94`) resolves the password (`ResolvePasswordAsync`: stored, `Ask` prompt, or password command with trust check), the TLS key passphrase, the SSH secret and proxy secret, opens the SSH tunnel or proxy forwarder, rewrites host / port to `127.0.0.1:<tunnel port>` with `TlsServerName`, opens the provider connection, reads the schema and the database list. `OpenDerivedAsync` opens other databases. `ConnectionSession` keeps `Connection`, `_tunnel`, `Transaction` (built on the connection in the constructor) read-only. The Oracle provider already reopens its bridge once (`OracleDatabaseConnection.cs:19-31`): same idea, generalised.

## Design decisions (final)
- `SessionManager.ReconnectAsync(ConnectionSession session, CancellationToken ct)`: on the root session: dispose the old connection (errors ignored) and the old tunnel, then run the same steps as `OpenAsync` (secrets resolved **again**: an `Ask` profile prompts again, a password command runs again; a changed SSH host key still goes through the host-key prompt), then `session.Replace(connection, tunnel, schema)`; derived sessions are reopened on the new tunnel the same way (`OpenDerivedAsync`), a derived database that fails stays `Lost` with its error. Cancellation or failure leaves the session `Lost` with the new reason.
- `ConnectionSession.Replace` (internal): swaps `Connection` and the tunnel, rebinds `SessionTransaction` to the new connection (`Mode` kept, state `None`, savepoint counter reset), keeps `ParameterValues`, schema replaced, `State = Connected`. `Connection` stays a public get-only property (its value changes; callers must not cache it: grep for fields holding `session.Connection` and fix them).
- Session state while it runs: `Reconnecting`; operations wait? No: they get `ConnectionLostException` with `session.reconnecting` until it ends (simple, no queue).
- Session state of the server: what died with the old connection is **not** restored and the user is told once (`session.reconnected` text): temporary tables, session variables (`SET search_path`, `SET NAMES`, `USE <db>` typed in a tab), prepared statements, advisory locks, and the rolled-back transaction. The tab's database stays the profile's (or the derived session's).
- Commands: `WorkspaceViewModel.ReconnectCommand(ConnectionSession?)` (default: the active session's root), and the palette action `session.reconnect`. History gets no entry.
- Texts (both catalogs): `session.reconnect` EN "Reconnect" FR "Reconnecter", `session.reconnecting` EN "Reconnecting to {0}..." FR "Reconnexion à {0}...", `session.reconnected` EN "Reconnected to {0}. Temporary tables, session settings and the rolled-back transaction were not restored." FR "Reconnecté à {0}. Les tables temporaires, les réglages de session et la transaction annulée n'ont pas été restaurés.", `session.reconnectFailed` EN "Reconnecting to {0} failed: {1}" FR "La reconnexion à {0} a échoué : {1}".

## Out of scope
- Doing it automatically (P25-10), the heads (P25-12, P25-13).

## Tasks
- [ ] Tests first (`tests/Squill.Presentation.Tests/Sessions/SessionReconnectTests.cs`, `FlakyProvider` and the existing `SessionManagerTests` fakes for tunnels and secrets): reconnect opens a new connection with a freshly resolved password (stored, `Ask` prompted again, command run again), disposes the old connection and tunnel, opens a new tunnel and connects through its new port; the same `ConnectionSession` and the same tab objects are kept; transaction mode kept, state `None`; a derived database is reopened; a failing reopen leaves `Lost` with the new reason and does not leak the new tunnel; cancelling the `Ask` prompt leaves `Lost` silently. See them fail.
- [ ] Implement.
- [ ] Container test (`tests/Squill.Data.Postgres.Tests`, plus MySQL and SQL Server projects): kill the session, see `Lost`, `ReconnectAsync`, run a statement in the **same** tab: it works; a pending grid edit made before the loss is saved after the reconnect.
- [ ] SSH: `rtk pwsh eng/run-docker-tests.ps1 -Engine ssh`: a test that restarts the SSH server container (or kills the `sshd` child of the session), sees `Lost`, reconnects through a new tunnel.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, container runs `postgres`, `mysql`, `sqlserver`, `ssh` green.

## Risks
- Anything that cached `session.Connection` in a field (readers, compare, activity, security view-models) keeps the dead one: the grep in the tasks is the guard; such holders read it through the session instead.
- A reconnect must never replay a statement (P25-10 decides retries, only for reads).

## Suggested commit message
Reconnect a lost session in place, with fresh secrets and a new SSH tunnel, keeping its tabs and edits
