# P24-03 - Platform: one bounded process runner shared by the password command and the CLI assistant

Status: done
Depends on: none

## Goal
The CLI assistant (P24-04) must run a third-party program with the same safety rules as the password command of P21-20: no shell, an argument list, a neutral working directory, a timeout, bounded output, cancellation that kills the whole process tree. Those rules live today inside `PasswordCommandRunner` only. Move them into one small Platform runner, make `PasswordCommandRunner` use it (behaviour unchanged), and add what the assistant needs: text written to standard input, a caller-chosen working directory, and a guard for Windows batch files (`.cmd` / `.bat`, which Windows runs through `cmd.exe`).

Exists today (checked in the code at `97eeb7a`):
- `src/Squill.Platform/Secrets/PasswordCommandRunner.cs`: `Split(commandLine)` (white space separates, double quotes group, backslash literal; `""` gives an empty argument), `RunAsync`: `ProcessStartInfo` with `UseShellExecute = false`, `ArgumentList`, redirected stdin (closed at once), stdout and stderr (UTF-8), `CreateNoWindow`, working directory `Environment.SystemDirectory` (Windows) or `/`, linked timeout, `ReadBoundedAsync` (65,536 chars kept, the rest drained), `Kill(entireProcessTree: true)` on timeout or cancel; `PasswordCommandException` with `PasswordCommandFailure`.
- Tests: `tests/Squill.Platform.Tests/PasswordCommandTests.cs` (fake programs are `powershell.exe -NoProfile -NonInteractive -Command` on Windows, `sh -c` elsewhere).
- `GitClient` and `NativeBackupTools` start processes their own way; they are not touched by this card.

## Design decisions (final)
- New folder `src/Squill.Platform/Processes/`:
  - `BoundedProcessRequest` (sealed record): `FileName`, `Arguments` (`IReadOnlyList<string>`), `StandardInput` (`string?`; `null` closes stdin at once), `WorkingDirectory`, `Timeout`, `MaxOutputChars`.
  - `BoundedProcessResult` (sealed record): `ExitCode`, `StandardOutput`, `StandardError`, `OutputTruncated` (true when stdout passed `MaxOutputChars`; the rest was drained and dropped).
  - `BoundedProcessFailure` enum `{ StartFailed, TimedOut, UnsafeArgument }` and `BoundedProcessException` (`Failure`, `Detail`); the message never contains stdin or stdout.
  - `IBoundedProcessRunner` with `Task<BoundedProcessResult> RunAsync(BoundedProcessRequest request, CancellationToken ct)` and the sealed implementation `BoundedProcessRunner`.
  - `static IReadOnlyList<string> SplitArguments(string text)`: the current `PasswordCommandRunner.Split` rules, moved here; `PasswordCommandRunner.Split` stays public and delegates (its callers and tests do not change). It returns an empty list for an empty text (the password command keeps its own "empty is invalid" check).
- Runner rules: `UseShellExecute = false`, every argument through `ArgumentList` (never a joined string), `CreateNoWindow`, UTF-8 stdout and stderr, stdin encoding UTF-8 **without BOM**; stdin text is written on its own task **while** stdout and stderr are read (a prompt larger than the pipe buffer must not deadlock against a program that writes before it has read everything), then stdin is closed; timeout and caller cancellation both kill the entire process tree; on caller cancellation `OperationCanceledException` is thrown, on timeout `BoundedProcessException(TimedOut)`; stderr is kept to its first 4,000 chars.
- **Batch file guard** (Windows only): when `FileName` ends with `.cmd` or `.bat` (any case), every argument must contain none of `" % ! ^ & | < > ( )`, a backquote, CR or LF; otherwise `BoundedProcessException(UnsafeArgument)` before anything starts. Reason: .NET passes a batch file to `cmd.exe`, whose parsing of quoted arguments is not safe for arbitrary text (the "BatBadBut" class of bugs). The assistant never passes the prompt as an argument (P24-04), so this only constrains the user's own argument template; npm-installed CLIs (`claude.cmd`, `codex.cmd`, `gemini.cmd`) keep working with ordinary flags.
- `PasswordCommandRunner.RunAsync` becomes: split, build a request (`StandardInput = null`, the neutral working directory, its timeout, 65,536 chars), run, map `StartFailed` / `TimedOut` / exit code / empty output to the existing `PasswordCommandFailure` values exactly as today. Its public API does not change.
- AOT: only `System.Diagnostics.Process`, no reflection, no new package.

## Out of scope
- Moving `GitClient` or `NativeBackupTools` onto the runner (possible later, not needed). Environment variable changes (the child inherits SQuilL's environment, as the password command does today). Any assistant code (P24-04).

## Tasks
- [x] Tests first, new `tests/Squill.Platform.Tests/BoundedProcessRunnerTests.cs`, fake programs as in `PasswordCommandTests` (`powershell.exe` / `sh`): stdin text reaches the program byte for byte (the fake prints the hex of the raw stdin bytes: UTF-8, no BOM, a non-ASCII character included); a stdin of 1 MB with a program that writes 1 MB of output does not deadlock (finishes well inside the timeout); stdout over the cap sets `OutputTruncated` and keeps exactly `MaxOutputChars`; non-zero exit code and stderr are returned; timeout kills the tree (the fake starts a child sleeper, its process id is gone after the call); caller cancellation throws `OperationCanceledException` and kills the tree; the working directory is the requested one; a program that does not exist gives `StartFailed`; arguments with shell metacharacters reach a normal executable unchanged; Windows only: a `.cmd` written by the test refuses an argument with `&` or `"` (`UnsafeArgument`, nothing started) and runs with plain flags (and an empty argument). `SplitArguments`: same cases as `Split`, plus empty text gives an empty list. See them fail.
- [x] Implement; switch `PasswordCommandRunner` to the runner. `PasswordCommandTests` must stay green **unchanged**.
- [x] Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)), XML doc grep on the new files.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green (with `PasswordCommandTests` untouched), no `Process.Start` added outside `Processes/` (grep).

## Risks
- Deadlock between writing stdin and reading stdout: the 1 MB in / 1 MB out test is the guard.
- `Kill(entireProcessTree: true)` on a program already gone throws `InvalidOperationException`: keep the existing catch.

## Suggested commit message
Share one bounded process runner between the password command and the coming CLI assistant

## Done notes
- `Processes/` added; `PasswordCommandRunner` delegates (its tests unchanged). Tests were written together with the runner (not seen failing first). The timeout test uses 25 s because a cold `powershell.exe` can take over 8 s to write its child pid under full parallel load.
- Stderr is kept to 4,000 chars by the runner; the password command still shows 500. Verified on Windows only (the `sh` branches are not run here).
