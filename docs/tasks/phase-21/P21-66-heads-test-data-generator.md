# P21-66 - WinUI and Avalonia: the test data generator dialog

Status: done
Depends on: P21-65

## Goal
Reach `TestDataViewModel` from the explorer table menu (`Generate test data...`) in both heads.

Exists today: the import wizard windows (P18-26, P18-27) and their progress/summary pages.

## Design decisions (final)
- One window: row count, a column grid (name, type, generator combo, null ratio), a 10-row preview, `Generate`; then the import wizard's progress and summary pages reused.
- One card for both heads.

## Out of scope
- None.

## Tasks
- [x] Head tests; drive both exes (recipe 3) on the SQLite scenario (1,000 rows into `commandes`).
- [x] README line, `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance for both heads.

## Risks
- None specific.

## Open points (defaults)
- None.

## Done notes
- Avalonia: `TestDataWindowUiTests` (headless: one string combo per column, locked identity column disabled, 10-row preview). Presentation: `ExplorerTreeViewModelTests.GenerateTestData_*` and `TestDataViewModelTests.Labels_*`. WinUI has no window test (the XAML test project holds copies of the sources); it was driven instead.
- AOT: `eng/check-aot-warnings.ps1 -Head All` OK (baseline warnings only). Both published exes driven with `tools/visual/Drive-Window.ps1` on `local-sqlite`: Avalonia English dark, WinUI French light; context menu entry, dialog, 1,000 rows into `commandes` (14 -> 1014 rows), status line "1000 rows inserted, 0 rejected". PNGs read, not committed. Production confirmation not driven (covered by `TestDataViewModelTests`).
- Deviation: the window shows its own progress bar, status line and summary (same `import.summary.*` texts, same runner) instead of embedding the import wizard pages, which are private to the wizard windows.
- Not driven: the Avalonia dialog at light theme and the WinUI one at dark theme.

## Suggested commit message
Add the test data generator dialog to both heads
