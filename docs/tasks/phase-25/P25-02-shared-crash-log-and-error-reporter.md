# P25-02 - Shared crash log and an unexpected-error reporter for both heads

Status: todo
Depends on: none

## Goal
Give both heads one way to survive an exception nobody caught: write it to `logs/crash.log`, show one readable error to the user, and keep running. Today WinUI only logs (and misses dispatcher exceptions entirely), Avalonia does nothing ([investigation](investigation.md) section 2, cause 2). This card builds the shared pieces; P25-03 (WinUI) and P25-04 (Avalonia) wire them.

Exists today: `src/Squill.App.WinUI/CrashLog.cs` (internal static, `Install(path)` hooks `AppDomain.UnhandledException` and `TaskScheduler.UnobservedTaskException`, `Format`, `Write` never throws), installed by `App.xaml.cs:37-38`. `src/Squill.App.Shared/` holds code linked into both heads with `<Compile Include=... Link=...>` (`LoomSqlProviders.cs`, `LoomTerminalHost.cs`). `IDialogService.ShowErrorAsync(title, message)` exists in both heads.

## Design decisions (final)
- Move `CrashLog.cs` to `src/Squill.App.Shared/CrashLog.cs` (namespace `Squill.App.Shared`), linked by both head csproj files; WinUI behaviour unchanged. Its tests (if any in `tests/Squill.App.WinUI.Tests`) move with it or keep working through the link.
- New `src/Squill.Presentation/Errors/UnexpectedErrorReporter.cs` (public sealed): `Report(string source, Exception error)`. It (1) calls a `log` delegate given at construction (the heads pass `CrashLog.Write`), (2) posts to the UI dispatcher one `ShowErrorAsync(UiText.Get("app.unexpectedError.title"), message)`, where the message is `UiText.Format("app.unexpectedError.message", error.Message, logPath)`; (3) shows **at most one dialog at a time** and drops a repeat of the same exception type and message within 10 seconds (counts them, the next dialog says "(n more)" through `app.unexpectedError.more`); (4) never throws. Built by `AppComposition.Create` (optional `log` and `logPath` parameters) and exposed as `AppServices.Errors`.
- `IsFatal(Exception)`: `OutOfMemoryException`, `AccessViolationException`, `InsufficientExecutionStackException`, `SEHException`, `BadImageFormatException`, `InvalidProgramException`: the reporter logs them and returns `false` so the head lets the process end; everything else returns `true` (handled).
- Texts (both catalogs):

| Key | EN | FR |
|---|---|---|
| `app.unexpectedError.title` | Unexpected error | Erreur inattendue |
| `app.unexpectedError.message` | SQuilL hit an error it did not expect and kept running: {0}. Details were written to {1}. | SQuilL a rencontré une erreur imprévue et continue de fonctionner : {0}. Les détails ont été écrits dans {1}. |
| `app.unexpectedError.more` | ({0} more like it) | ({0} autres identiques) |

## Out of scope
- Hooking any handler in the heads (P25-03, P25-04). Connection-lost wording (P25-08 shows a specific banner instead of this dialog).

## Tasks
- [ ] Tests first, `tests/Squill.Presentation.Tests/Errors/UnexpectedErrorReporterTests.cs` with `FakeDialogService` and `ImmediateDispatcher`: one report gives one log call and one error dialog with the message and path; two identical reports within 10 s give one dialog, a third after 10 s (fake `TimeProvider`) gives a dialog with "(1 more like it)"; a report while a dialog is open is queued, not shown on top; a throwing log delegate or dialog does not escape; `IsFatal` for the listed types. See them fail.
- [ ] Move `CrashLog`, add the reporter, the texts and the `AppComposition` wiring (heads pass `null` until P25-03 / P25-04).
- [ ] Catalog parity and used-keys tests green; XML doc grep.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` and `Squill.Windows.slnx` 0 warnings, `rtk bypass dotnet test --solution Squill.Windows.slnx -c Release` green.

## Suggested commit message
Share the crash log between the heads and add a reporter that shows one error instead of ending the app
