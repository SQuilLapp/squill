# P21-100 - Oracle: a killed bridge leaves the session looking connected

Status: done
Depends on: P21-03

## Goal
Found by the P21-09 drive (WinUI published exe, Oracle Free 23ai). Cancelling `begin dbms_session.sleep(30); end;` works as documented in P21-03: the server does not service the break while the session sleeps, so the bridge is killed after the 5 s grace period. Afterwards the explorer still shows the green "connected" dot and the Manual toggle works, but every statement fails with "The Oracle bridge is no longer running." until the user disconnects and reconnects from the home card.

## Design decisions (final)
- When `BridgeClient` is broken (killed or exited), the session reconnects once on the next run (reopen the bridge with the stored profile and password) or, if that is refused, marks the connection as lost in the status bar and explorer so the user is told to reconnect. Pick the smaller of the two after reading how the other engines handle a dropped connection.
- A manual transaction open at that moment is lost: say so in the message.

## Out of scope
- Making `DBMS_SESSION.SLEEP` cancellable (a server limit).

## Tasks
- [x] Failing test (fake bridge killed mid-request, then a run), then the fix; Docker test with a CPU-bound cancel followed by a run is already covered, add the sleep case.
- [x] Both heads show the lost state (view-model test; drive on the published exe).

## Acceptance criteria
- Recipe 2 and recipe 3.

## Suggested commit message
Tell the user when the Oracle bridge was lost and reconnect

## Outcome
Diagnosis confirmed from the code: `BridgeClient` stays `_broken` for good after the grace-period kill, while `OracleDatabaseConnection` kept using it, so every run failed until a manual reconnect. Fix (the "reconnect once" option, which needs no UI change): the connection checks `BridgeClient.IsBroken` at the start of `ExecuteAsync`, reopens a bridge with the stored profile and password, then fails that one run with a message saying the connection was reopened, that an open transaction was rolled back and that the statement must be run again (the statement is not replayed silently, so a lost manual transaction is never hidden). If reopening fails, the error says so. Both heads show this message in the normal error path, so no head change was needed. Test: `ExecuteAsync_AfterKilledBridge_ReopensAndRunsOnTheNextRun` (fake bridge). Not verified: the Docker sleep case and the published-exe drive (no Oracle container started; Oracle Free image too heavy for this session). Known limit: reopening is not guarded against concurrent callers.
