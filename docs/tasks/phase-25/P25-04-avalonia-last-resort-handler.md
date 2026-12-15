# P25-04 - Avalonia: an exception nobody caught is logged and shown, the app keeps running

Status: todo
Depends on: P25-03

## Goal
The Avalonia head installs no unhandled-exception handler at all: an exception on the UI thread ends the process with `0xC0000409` and SQuilL logs nothing (measured on the published exe, [investigation](investigation.md) section 4). Install the same last resort as WinUI (P25-03).

Exists today: `src/Squill.App.Avalonia/Program.cs` (Velopack, single instance, `StartWithClassicDesktopLifetime`), `App.axaml.cs:39` `OnFrameworkInitializationCompleted` builds `AppServices`. No `CrashLog`, no `Dispatcher.UIThread.UnhandledException`, no `AppDomain` / `TaskScheduler` hooks.

## Design decisions (final)
- `Program.Main`: `CrashLog.Install(<data dir>/logs/crash.log)` (same `SQUILL_DATA_DIR` rule as WinUI `App.xaml.cs:36-37`) before `StartWithClassicDesktopLifetime`.
- `App.OnFrameworkInitializationCompleted`: `Dispatcher.UIThread.UnhandledException += (_, e) => { Errors.Report("UI dispatcher", e.Exception); e.Handled = !UnexpectedErrorReporter.IsFatal(e.Exception); }`. Avalonia routes exceptions of posted callbacks (and so of `AsyncRelayCommand`'s rethrow) to this event; no synchronization-context wrapper is needed unless the drive shows otherwise.
- `TaskScheduler.UnobservedTaskException`: log and `SetObserved()` (as WinUI).

## Out of scope
- The escaping paths (P25-01, P25-07).

## Tasks
- [ ] Tests first in `tests/Squill.App.Avalonia.Tests` (headless Avalonia, as the existing tests): an exception thrown from a `Dispatcher.UIThread.Post` callback is reported once and the dispatcher keeps running (a second posted callback runs); a fatal type is not marked handled. See them fail.
- [ ] Implement.
- [ ] Drive on the published exe (`rtk dotnet publish src/Squill.App.Avalonia -c Release -r win-x64 -o <scratch>`; popups are invisible to the capture tools, check the dialog through the window list / UIA dump): connect to a container PostgreSQL, kill the backend, click the explorer Refresh button (at DPI 1.5 use logical coordinates or `-Name` from a `Dump`): app alive, one "Unexpected error" dialog, entry in `logs/crash.log`. Captures dark French and light English.
- [ ] The last head card of the handler pair: `CHANGELOG.md` line under the unreleased section ("An unexpected error no longer closes SQuilL: it is logged and shown").
- [ ] Close everything started.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green, `rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive recorded.

## Suggested commit message
Avalonia: log and show exceptions that escape the UI thread instead of closing the app
