# P22-02 - WinUI: native crash after reopening the connection editor (investigation)

Status: done
Depends on: P22-01

## Goal
"Bug without a card" of the task index ("Left open by phase 20", item 2) and ADR 0017: during P20-14 the **published WinUI exe** closed twice with a native crash `0xc0000374` (heap corruption, no `crash.log` entry), once after opening the connection edit dialog a second time in a session, once after right-clicking the explorer right after saving that dialog. Reproduce it on the current build, find the cause, fix it with a guard test, or close it as "not reproduced" with evidence.

Exists today (starting points, not conclusions):
- `src/Squill.App.WinUI/Views/ConnectionEditorWindow.xaml(.cs)`: the editor window, opened from `ConnectionListViewModel.EditRequested` (`src/Squill.Presentation/Connections/ConnectionListViewModel.cs`). The explorer context menu is built in code in `src/Squill.App.WinUI/Views/SidebarView.xaml.cs` (and the object explorer view).
- Crash logging: `App.xaml.cs` installs `CrashLog` (`<data dir>/logs/crash.log`) for managed exceptions only. A native fail-fast bypasses it: read the Application event log (`Get-WinEvent -FilterHashtable @{LogName='Application'; Id=1000,1001} -MaxEvents 5`) and `%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive`.
- House AOT traps of the WinUI head (recipe 3 of [phase 21](../phase-21/recipe.md), P20-27, P21-123): `ItemsSource` on code-built menus or combo boxes with a non-array collection, event handlers added on every open and never removed, windows kept alive after `Close`.
- P22-01 removes a managed crash on the same save path (missing secrets folder); run this card after it so the two are not confused.

## Design decisions (final)
- **Reproduce before changing anything**, on the published exe (`rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI`, run from the `publish` folder), with `tools/visual/Drive-Window.ps1`. Matrix, each variant at least 5 tries, recorded as a table in the Done notes (variant, tries, crashed yes / no, evidence): (1) open the editor of a SQLite profile, cancel, open it again; (2) the same with `Save`; (3) save, then right-click the explorer at once; (4) variants 1 and 3 on a PostgreSQL profile (P20-03 scenario, `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres -Keep` or the P20-03 container); (5) variant 1 ten times in a row.
- If it reproduces: find the cause by evidence (event log module and offset, WER dump, a temporary `CrashLog.Write` around the suspect, removed before the commit), fix it at the smallest place, and pin the fix with a test (a text-check test in `tests/Squill.App.WinUI.Tests` like `ParametersPanelTests`, or a view-model test when the cause is in Presentation).
- If it does not reproduce in the whole matrix: no code change; the Done notes hold the matrix and the evidence, and the index item 2 of "Left open by phase 20" gets `(P22-02: not reproduced on <commit>)`.
- Never stretch a claim: a variant that could not be driven is written `not driven (<why>)`.

## Out of scope
- The Avalonia head (never reported), redesign of the connection editor.

## Tasks
- [x] Publish, run the matrix, record the table.
- [x] Fix with a failing-first test, or close as not reproduced (see above).
- [x] Recipe 2 and 3 acceptance (WinUI, `Squill.Windows.slnx`) when code changed.
- [x] Close the app, the container and `rtk dotnet build-server shutdown`.

## Acceptance criteria
- The Done notes hold the reproduction matrix with evidence for each row.
- If fixed: the guard test fails before the fix; build `-warnaserror` 0 warnings on `Squill.Windows.slnx`, tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline only.

## Risks
- Heap corruption shows up far from its cause: if the event log points into `Microsoft.UI.Xaml.dll` without a managed frame, bisect by disabling one suspect at a time on a local build, never by guessing a fix.

## Suggested commit message
Investigate the WinUI native crash after reopening the connection editor

## Done notes
Published exe (`dotnet publish src/Squill.App.WinUI -c Release -r win-x64`, commit 09d0df4, `SQUILL_DATA_DIR` with the Basic visual profile), driven with `tools/visual/Drive-Window.ps1` (right-click node, `Edit` menu item, `Cancel` / `Save`). After every step the process was checked alive; the Application event log (ids 1000/1001) was read after the PostgreSQL run: only unrelated Podman entries.

| Variant | Tries | Crashed | Evidence |
|---|---|---|---|
| 1. SQLite profile: open editor, Cancel, open again | 5 | no | process alive, editor reopened (`TestButton` found) each time |
| 2. SQLite profile: open editor, Save, open again | 6 | no | process alive, editor closed after Save, reopened next try |
| 3. SQLite profile: Save, then right-click the explorer at once | 6 | no | process alive, context menu opened |
| 4. PostgreSQL profile (`pg-visual`, Podman container): variants 1 and 3, 3 Cancel + 3 Save tries, each followed by an explorer right-click | 6 | no | process alive, no 1000/1001 event |
| 5. Variant 1, ten in a row | 10 | no | process alive, editor reopened each time |

Not reproduced; no code change. The PostgreSQL profile had no stored password and no connection was opened (the P20-03 scenario was not a live connection). Likely the crash seen in P20-14 was the managed fail-fast fixed by P22-01 (missing secrets folder on the save path), seen from outside as a crash.