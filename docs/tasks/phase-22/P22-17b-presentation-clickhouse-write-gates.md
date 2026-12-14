# P22-17b - Presentation: refuse every write path on ClickHouse before any statement

Status: done
Depends on: P22-17a

## Goal
Every Presentation flow that writes to a database (grid commit, import, data compare sync, schema compare apply, designer, rename, security, drop tables) refuses on a ClickHouse session with the read-only message **before any statement is sent**, and `SqlRunner.BeginScopeAsync` refuses as a safety net. A source-scan test keeps the list complete when a new write path appears.

Exists today (checked in the code at `ac4fa2c`; P22-17a adds `ReadOnlyEngine.Reason(DatabaseDialect)` in `src/Squill.Presentation/Sessions/ReadOnlyEngine.cs`, `DdlGenerators.SupportsTransactions`, the UiText `engine.readOnly.clickhouse`, and `UsesTransactionalDdl` / `CanDesign` false for ClickHouse):
- `SqlRunner.BeginScopeAsync` (`src/Squill.Presentation/Sessions/SqlRunner.cs` ~79) sends a savepoint when the session transaction is open, else `BeginAsync` sends `TransactionSql.Begin(d) ?? "BEGIN"` (`TransactionSql.Begin` answers `"BEGIN"` for an unknown dialect).
- Write entries, each with its `BeginScopeAsync` and / or `ProductionRequestBuilder.ConfirmWriteAsync` call (the only two calls a write path makes before its statements):
  | Entry | File (line of the call) | Notes |
  |---|---|---|
  | `ResultEditorViewModel.CommitAsync` (private) | `Editing/ResultEditorViewModel.cs` (~232 confirm) | then `EditCommitter.CommitAsync` |
  | `EditCommitter.CommitAsync` | `Editing/EditCommitter.cs` (~77 begin, first statement) | not a UI class |
  | `ImportRunner.RunAsync` | `Import/ImportRunner.cs` (~66 and ~211 begin, via `InsertRangeAsync`) | returns `run.Result(ImportOutcome.Failed, message)` for refusals (~48-51) |
  | `DataCompareViewModel.ExecuteScriptAsync` | `Compare/DataCompareViewModel.cs` (~544 confirm, ~559 begin) | sources come from `CompareEndpoint.List`, which P22-17a makes skip ClickHouse |
  | `SchemaCompareViewModel.ExecuteScriptAsync` | `Compare/SchemaCompareViewModel.cs` (~787 confirm, ~822 begin) | same |
  | `TableDesignerViewModel.ApplyAsync` | `Designer/TableDesignerViewModel.cs` (~251 confirm, ~278 begin) | `AddDesigner` already refuses through `CanDesign` |
  | `RenameRefactoringViewModel.RunDdlAsync` | `Refactoring/RenameRefactoringViewModel.cs` (~242 confirm, ~263 begin) | `BuildDdl` already throws `rename.error.noDdl` through `CanDesign` |
  | `SecurityViewModel.ApplyAsync` | `Security/SecurityViewModel.cs` (~500 begin) | public ctor needs `ISecurityReader` (ClickHouse has none); tests use the internal ctor (~48) |
  | `WorkspaceViewModel.DropTablesCoreAsync` | `Workspace/WorkspaceViewModel.cs` (~989 confirm, ~1002 begin) | statements come from `DdlGenerators.For(d).DropTable`, which throws on ClickHouse since P22-17a |
  | `RestoreDialogViewModel.ConfirmAsync` | `Restore/RestoreDialogViewModel.cs` (~197 confirm) | needs a restore tool or SQL Server; `NativeBackupTools.ToolName(ClickHouse, ...)` is `null`, so no ClickHouse restore exists |
- **The `BeginScopeAsync` throw alone is not enough**: designer, rename, schema compare and drop tables call `BeginScopeAsync` only when `DdlGenerators.UsesTransactionalDdl(d)` is true (MySQL / Oracle style); it is false for ClickHouse, so these flows would send their DDL with no `BEGIN` at all. The gate must be at the entry.
- Existing tests per path, each with its own private fake `IDatabaseConnection` that records or gates statements: `tests/Squill.Presentation.Tests/Editing/EditCommitterTests.cs`, `Editing/ResultEditorViewModelTests.cs`, `Import/ImportRunnerTests.cs`, `Compare/DataCompareViewModelTests.cs`, `Compare/SchemaCompareViewModelTests.cs`, `Designer/TableDesignerViewModelTests.cs`, `Refactoring/RenameRefactoringViewModelTests.cs`, `Security/SecurityViewModelTests.cs`, `Workspace/WorkspaceDropTablesTests.cs`, `Restore/RestoreDialogViewModelTests.cs`, `Sessions/SqlRunnerTests.cs`. Source-scan precedent: `tests/Squill.App.WinUI.Tests/ThemeLookupScanTests.cs`.

## Design decisions (final)
- `SqlRunner.BeginScopeAsync`: when `!DdlGenerators.SupportsTransactions(dialect)` it throws `InvalidOperationException(ReadOnlyEngine.Reason(dialect))` first, before the `switch`, so nothing is sent (add the case to its `<exception>` doc). The UI never reaches it.
- Each entry in the table checks `ReadOnlyEngine.Reason(dialect)` as its **first** step, before building statements, before the production confirmation, before `BeginOperation`: UI view-models show the message through their existing error path (status text or `_dialogs.ShowErrorAsync`, the one the method already uses for refusals) and return; `ImportRunner.RunAsync` returns `run.Result(ImportOutcome.Failed, reason)`. `EditCommitter.CommitAsync` adds no check: its first statement is `BeginScopeAsync`, whose throw covers it (it is reached only through `ResultEditorViewModel`, which checks). `RestoreDialogViewModel` adds no check: no restore tool exists for ClickHouse.
- One source-scan test, `tests/Squill.Presentation.Tests/Safety/WritePathScanTests.cs`: lists the `.cs` files under `src/Squill.Presentation` (found from the test's folder upwards, as the other scan tests do) that contain `SqlRunner.BeginScopeAsync(` or `ProductionRequestBuilder.ConfirmWriteAsync(`, minus the two defining files (`Sessions/SqlRunner.cs`, `Safety/ProductionRequestBuilder.cs`). That set must equal the test's known list (the ten files of the table), and every listed file must contain `ReadOnlyEngine.Reason(` except the two exemptions, each written in the test with its reason (`EditCommitter.cs`: covered by the `BeginScopeAsync` throw; `RestoreDialogViewModel.cs`: no ClickHouse restore tool). A new write path then fails the test until it is gated.

## Out of scope
- New UI (the heads show the existing error paths); the query tab (statements typed by the user still run, P22-17a decision); tiles and drives (P22-19).

## Tasks
- [x] Tests first, see them fail, each next to the existing tests of its path and reusing that file's fake, with a session or profile of dialect ClickHouse:
  - `SqlRunnerTests`: `BeginScopeAsync` on ClickHouse throws with the read-only message and records **no** statement, with and without an open session transaction.
  - One test per entry of the table (except Restore): the flow ends with the read-only message and the fake records **zero** statements (and, where the file's dialog fake counts them, no confirmation was asked). `EditCommitterTests`: `CommitAsync` throws (or wraps) the read-only refusal and records zero statements.
  - `RestoreDialogViewModelTests`: a ClickHouse session offers no restore (`NativeBackupTools.ToolName` is `null` for every format).
  - `WritePathScanTests` as decided.
- [x] Implement the throw and the entry checks; XML doc grep.
- [x] `rtk bypass dotnet build Squill.slnx -c Release -warnaserror` (0 warnings), `rtk bypass dotnet test --solution Squill.slnx -c Release` green (no head code changes, so `Squill.Windows.slnx` only needs to build).
- [x] Done notes: the table above with, per entry, the gate line and its test name.
- [x] Close everything (`rtk dotnet build-server shutdown`).

### Done notes
Gate = `ReadOnlyEngine.Reason(dialect)` as the first step (the `BeginScopeAsync` throw uses the same call, equivalent to `!SupportsTransactions`).
| Entry | Gate | Test |
|---|---|---|
| `SqlRunner.BeginScopeAsync` | throws before the `switch` | `SqlRunnerTests.BeginScopeAsync_refuses_a_read_only_engine_without_sending_anything` |
| `ResultEditorViewModel.CommitAsync` | error dialog, return | `Commit_on_a_read_only_engine_is_refused_before_any_statement` |
| `EditCommitter.CommitAsync` | covered by the `BeginScopeAsync` throw (wrapped in `EditCommitException`) | `A_read_only_engine_is_refused_before_any_statement` |
| `ImportRunner.RunAsync` | `Failed` result | `Run_on_a_read_only_engine_fails_before_any_statement` |
| `DataCompareViewModel.ExecuteScriptAsync` | `ExecuteError`, return | `Running_on_a_read_only_target_is_refused_before_the_confirmation_and_any_statement` |
| `SchemaCompareViewModel.ExecuteScriptAsync` | `ExecuteError` + error dialog | `Execute_OnAReadOnlyTarget_IsRefusedBeforeTheConfirmationAndAnyStatement` |
| `TableDesignerViewModel.ApplyAsync` | status text + error dialog | none: the view-model cannot be built on ClickHouse (`ClickHouseDdlGenerator.CreateTable` throws in `Load`), so the entry check is unreachable defence in depth |
| `RenameRefactoringViewModel.RunDdlAsync` | `Error`, return false | `Apply_on_a_read_only_engine_sends_nothing_and_leaves_the_texts_alone` (stops earlier, at `BuildDdl`; the entry check is defence in depth) |
| `SecurityViewModel.ApplyAsync` | error dialog | `Apply_OnAReadOnlyEngine_IsRefusedBeforeAnyStatement` |
| `WorkspaceViewModel.DropTablesCoreAsync` | error dialog | `A_read_only_engine_refuses_the_drop_before_any_question_or_statement` |
| `RestoreDialogViewModel` | exempt, no tool | `ClickHouse_has_no_restore_tool` |
Scan: `Safety/WritePathScanTests.Every_write_path_checks_the_read_only_engine`.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); every write entry refuses ClickHouse with zero recorded statements (tests); the scan test is green and lists exactly the known files.

## Risks
- A flow that builds its statements before its confirmation could throw from `ClickHouseDdlGenerator` before the gate: put the check before the statement building, and keep the test's assertion on the message, not on an exception.
- A refused flow must leave its view-model usable (no `BeginOperation` left open, busy flags reset): assert one state flag per test where the view-model has one.

## Suggested commit message
Refuse every write path on ClickHouse before any statement is sent
