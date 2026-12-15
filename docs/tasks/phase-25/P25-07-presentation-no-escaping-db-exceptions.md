# P25-07 - Presentation: no database exception escapes a command or a fire-and-forget call

Status: todo
Depends on: P25-02

## Goal
Close every path listed in [investigation](investigation.md) section 5 where a provider exception leaves a `[RelayCommand]` (crash) or a fire-and-forget task (silently lost), and add a reusable fake provider that loses its connection on demand, so these paths stay covered.

## Design decisions (final)
- Shared test double `tests/Squill.Presentation.Tests/Fakes/FlakyProvider.cs` (`FlakyProvider : IDatabaseProvider`, `FlakyConnection : IDatabaseConnection, ITransactionProbe, IActivityReader, IConnectionHealth` once P25-05 exists; until then without `IConnectionHealth`): returns a fixed schema and one-row results; `Lose()` makes every later call throw a configurable exception (default `IOException("connection reset")`) and `IsBroken` true; `ProbeThrows` makes `ProbeAsync` throw; counts calls. Later cards reuse it.
- Fixes (each with the smallest change at the cause):
  - `ExplorerTreeViewModel.RefreshAsync` / `RefreshDatabaseAsync` and `ExplorerFilterViewModel.RefreshAsync`: catch `Exception` (not `OperationCanceledException`) per session, keep refreshing the other sessions, show one `ShowErrorAsync(UiText.Get("explorer.refreshFailed"), ex.Message)` with the session name.
  - `SessionsMonitorViewModel.ActAsync`: catch every non-cancellation exception and show it as the existing action error.
  - `SessionTransaction.ResyncAsync`: a probe that throws (other than cancellation) is treated as `TransactionProbeResult.Unknown` (defence in depth next to P25-06's driver fix). Callers inside catch blocks (`QueryTabViewModel.RunStatementAsync` `:619/627/636`, `StatementScope.FailAsync` `:76`, `SessionTransaction.RunControlAsync:299`) are then safe; `StatementScope.FailAsync` keeps its "never throws" contract with a test.
  - `ImportRunner` `:157/163`: the `FailAsync` calls are inside the runner's error handling, and `ImportWizardViewModel.RunAsync` / `TestDataViewModel.GenerateAsync` show a failure instead of an empty result.
  - Fire-and-forget calls on database paths (`WorkspaceViewModel` `_ = OpenTableOnAsync`, `_ = FollowOnAsync`, `_ = DumpOnAsync`, `_ = RestoreOnAsync`, `_ = RenameOnAsync`, `_ = ImportOnAsync`, `_ = TestDataOnAsync`, `_ = security.LoadAsync()`, `_ = dump.LoadAsync`, `_ = testData.RefreshPreviewAsync()`, `ExplorerTreeViewModel` `_ = OpenDatabaseAsync`, `SessionsMonitorViewModel` `_ = RefreshAsync()`): go through one helper `Forget(Task task, string source)` in Presentation that observes the task and sends a non-cancellation exception to `UnexpectedErrorReporter` (P25-02). Grep after the change: no `_ = <...>Async(` left in `src/Squill.Presentation` on a path that reaches a connection without the helper (list the remaining ones and why in the Done notes).
- Texts: `explorer.refreshFailed` EN "Refreshing {0} failed" / FR "L'actualisation de {0} a échoué".

## Out of scope
- Knowing that the connection is lost and offering to reconnect (P25-08, P25-09). Head code (none needed).

## Tasks
- [ ] Tests first with `FlakyProvider`: for each fixed path, the command invoked through `ICommand.Execute` under a test `SynchronizationContext` that records posted exceptions (as the investigation harness) reports **nothing** to the context and shows the expected error; `StatementScope.FailAsync` with a throwing probe does not throw; a forgotten task that faults reaches the reporter once. See them fail (the explorer ones fail today with the exception posted to the context).
- [ ] Implement the fixes and the helper.
- [ ] Catalog parity, used keys, XML doc grep.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green. Container check: `rtk pwsh eng/run-docker-tests.ps1 -Engine mysql` (existing transaction flow tests still green).

## Suggested commit message
Catch database failures on every command path and observe fire-and-forget tasks
