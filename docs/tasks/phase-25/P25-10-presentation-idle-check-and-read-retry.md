# P25-10 - Presentation: check an idle session before use, reconnect automatically, retry reads once, never writes

Status: todo
Depends on: P25-09

## Goal
Make the owner's scenario (come back after a break, click something) just work: before the first operation on a session that has been idle for a while, check it is alive; if it is not, reconnect once by itself, then run the operation. If an operation fails because the connection was lost, retry it once after the reconnect **only** when it is a read that is safe to repeat. Never replay a write or anything inside a transaction.

## Design decisions (final)
- `ConnectionSession.LastActivity` (UTC, updated when any operation on it ends). `ConnectionSession.EnsureAliveAsync(ct)`: when `now - LastActivity > IdleCheck` (setting, default **5 minutes**) and the connection implements `IConnectionHealth`, runs `PingAsync(timeout: 5 s)`; if it fails, or `IsBroken`, marks `Lost` and, when automatic reconnect is allowed, calls `SessionManager.ReconnectAsync` (P25-09). Called at the start of the same entry points as `ThrowIfLost` (P25-08). Cost: one round trip only after an idle period, none while the user works.
- Automatic reconnect is allowed when: the setting `ReconnectAutomatically` is on (default **on**), the profile's password does not need a prompt (`PasswordSource.Ask` and an SSH key passphrase that is not stored need the user: then the session stays `Lost` and the banner offers Reconnect), and there was **no open transaction** at loss time (if there was, the user must read the "transaction rolled back" message first: no automatic reconnect for that loss; Reconnect is one click).
- Retry once after an automatic reconnect only for idempotent reads: schema reads (explorer refresh, expand a database, completion schema), activity monitor read, security reads, plan estimation (`EXPLAIN` without `ANALYZE`), and a query-tab statement whose `StatementClassifier` traits are `ReadOnly` with `Control == None`, in auto-commit mode, run alone (not a script). Everything else (DML, DDL, transaction control, `ANALYZE` plans, grid commit, designer apply, scripts, anything in manual mode or with an open transaction, `SELECT ... FOR UPDATE`, a function call that is not known read-only) is **not** retried: the result pane says `session.notRetried` ("The connection was lost while this statement ran; it may or may not have been applied on the server. The connection was re-established; check, then run it again.") for writes, or `session.lost.message` + the Reconnect offer when no reconnect happened.
- SQL Server's own transparent reconnect stays (driver level, outside transactions); this card does not add a second retry on top of it for writes.
- Settings (`AppSettings`, clamped, both catalogs for the labels in P25-12): `ConnectionIdleCheckMinutes` (default 5, 0 = never, 1 ... 120), `ReconnectAutomatically` (default true).

## Out of scope
- Keep-alive packets (P25-11). UI (P25-12, P25-13).

## Tasks
- [ ] Tests first (fake `TimeProvider`, `FlakyProvider`): no ping while the session is used within 5 minutes; after 6 idle minutes a dead connection is detected by the ping before the statement runs, the session reconnects and the statement runs once on the new connection (the dead connection received nothing); a `SELECT` that fails with a lost error is retried exactly once after the reconnect; an `UPDATE`, a statement in manual mode, a script, a grid commit and a designer apply are never retried and show `session.notRetried`; an `Ask` profile is not reconnected automatically; a loss with an open transaction is not reconnected automatically; `ReconnectAutomatically = false` never reconnects; a failing reconnect leaves `Lost` and the original error shown. See them fail.
- [ ] Implement.
- [ ] Container tests (PostgreSQL, MySQL, MariaDB, SQL Server in their projects): open a session, kill it server-side, advance the idle clock (inject the `TimeProvider` used by the session), run `select 1` in the same tab: it succeeds after an automatic reconnect; run an `UPDATE` after another kill: not retried, message shown, row unchanged on the server.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres|mysql|mariadb|sqlserver` green.

## Risks
- A "read" that has side effects (a function call, `SELECT nextval(...)`): only statements the classifier marks read-only and that contain no function call outside a known read-only list are retried; when unsure, do not retry.
- The ping must not run on every keystroke-driven completion request: `LastActivity` is updated by completed operations only, and the ping runs at most once per idle period.

## Suggested commit message
Check idle sessions before use, reconnect them automatically and retry safe reads once
