# P25-03 - WinUI: an exception nobody caught is logged and shown, the app keeps running

Status: todo
Depends on: P25-02

## Goal
In the WinUI head an exception that escapes a command or a property-changed handler ends the process with the stowed exception `0xC000027B` and **writes nothing** to `crash.log` ([investigation](investigation.md) section 2, cause 2: measured on the published exe after a killed PostgreSQL backend). Catch every such exception at the UI thread, log it, show the P25-02 dialog, and keep the app alive, except for the fatal types.

Exists today: `App.xaml.cs:36-38` installs `CrashLog` and a `UnhandledException` handler that only logs (`e.Handled` never set). The rethrow path is CommunityToolkit.Mvvm 8.4.2 `AsyncRelayCommand.Execute` -> `async void AwaitAndThrowIfFailed`, which throws on the captured `SynchronizationContext` (WinUI's `DispatcherQueueSynchronizationContext`); WinUI does not route an exception thrown inside a `DispatcherQueue` callback to `Application.UnhandledException`.

## Design decisions (final)
- `src/Squill.App.WinUI/GuardedSynchronizationContext.cs` (internal sealed): wraps the UI thread's current context; `Post` and `Send` run the callback inside `try/catch`, and a caught exception goes to `AppServices.Errors.Report("UI dispatcher", ex)`; if `IsFatal` the exception is rethrown (process ends as today, after logging). `CreateCopy` returns a guarded copy. Installed in `App.OnLaunched` on the UI thread (`SynchronizationContext.SetSynchronizationContext`) before the main window is created.
- `Application.UnhandledException`: `e.Handled = !IsFatal(e.Exception)` after `Report`.
- `TaskScheduler.UnobservedTaskException`: logged (as today) and `SetObserved()`; no dialog (it arrives late on the finalizer thread; P25-07 removes the DB sources).
- `AppComposition.Create` receives `CrashLog.Write` and the log path (P25-02 parameters).

## Out of scope
- Avalonia (P25-04). Fixing the escaping paths themselves (P25-01, P25-07).

## Tasks
- [ ] Tests first in `tests/Squill.App.WinUI.Tests`: `GuardedSynchronizationContext` over a test context: a throwing `Post` callback is reported and not rethrown; a fatal type is rethrown after the report; `CreateCopy` keeps guarding; an `async void` method that throws after an `await` while the guarded context is current is reported (no test-host crash). See them fail.
- [ ] Implement and wire in `App.xaml.cs`.
- [ ] Check in the drive that `SynchronizationContext.Current` after an `await` in a click handler is the guarded one (if WinUI resets it per callback, install it again from `MainWindow`'s first `DispatcherQueue` callback and say so in the Done notes; if neither works, stop with a report: the fix then becomes a try/catch command wrapper in Presentation).
- [ ] Drive (recipe 3 of the [phase 21 recipe](../phase-21/recipe.md)) on the published exe with a scratch `SQUILL_DATA_DIR`, profile on a container PostgreSQL (`POSTGRES_HOST_AUTH_METHOD=trust` or an `Ask` password; see investigation section 3): connect, `pg_terminate_backend` every client backend, click the explorer Refresh button. Before P25-07 this path still throws: the app must stay alive, show "Unexpected error" once, and `logs/crash.log` must hold the entry. Capture dark French and light English, read the PNGs.
- [ ] Close the app, `dotnet build-server shutdown`, remove the container and the scratch folder.

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.Windows.slnx -c Release` green, `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI` baseline only, the drive above recorded.

## Risks
- A swallowed exception can leave a view-model half updated (for example `IsRunning` stuck true). The dialog says the app kept running; P25-07 removes the known sources. Never swallow the fatal types.
- Re-entrancy: the dialog is shown through the dispatcher, never synchronously inside the guarded callback.

## Suggested commit message
WinUI: catch exceptions that escape the UI thread, log them and keep the app running
