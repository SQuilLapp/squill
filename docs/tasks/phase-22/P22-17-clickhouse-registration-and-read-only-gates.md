# P22-17 - ClickHouse: dialect, provider registration and the read-only gates

Status: todo
Depends on: P22-16

## Goal
Make ClickHouse a `DatabaseDialect` with a registered provider, and make every write path that assumes transactions or row editing refuse cleanly on it (no `BEGIN` sent, no editable grid). Head tiles and icons come in P22-19, the SQL dialect pieces in P22-18.

Exists today (checked in the code at `14f14d9`):
- `src/Squill.Core/DatabaseDialect.cs` (`PostgreSql, MySql, SqlServer, Sqlite, Oracle, Informix`). Adding a value breaks the tests that loop over every value until each place handles it: `tests/Squill.App.WinUI.Tests/ConnectionEditorFormatTests.cs`, `tests/Squill.App.Avalonia.Tests/EngineIconTests.cs` and `LayoutOverlapTests.cs` (~124), `tests/Squill.Sql.Tests/SymbolResolverTests.cs` (~216). Head tiles and icons belong to P22-19, so this card adds the minimum head entries those tests need (an `EngineName` and a letter badge reusing an existing style) and P22-19 draws the real tile and icon.
- Composition: `src/Squill.App.WinUI/App.xaml.cs` (~75) and `src/Squill.App.Avalonia/App.axaml.cs` (~48) `providers.Register(...)`, project references in both head csproj files; `ProviderRegistry` (`src/Squill.Data/ProviderRegistry.cs`).
- `ConnectionEditorViewModel.DefaultPort(DatabaseDialect)` (~296); `HomeRecentCardViewModel` (~24, 34) letters and name; `CompareFormat` (~51) badge.
- No capability record: "cannot do X" is an optional interface (`ITransactionProbe`, `IPlanReader`, `IActivityReader`, `ISecurityReader`) or a dialect switch. `SessionTransaction.IsSupported => _connection is ITransactionProbe` (`src/Squill.Presentation/Sessions/SessionTransaction.cs` ~48) already turns manual mode off for an engine without the probe.
- **Gaps for an engine without transactions**: `SqlRunner.BeginScopeAsync` (`src/Squill.Presentation/Sessions/SqlRunner.cs` ~79) always sends `TransactionSql.Begin(d) ?? "BEGIN"` or a savepoint; its callers are the grid commit (`Editing/EditCommitter.cs` ~77), import (`Import/ImportRunner.cs` ~66, ~211), data compare (`Compare/DataCompareViewModel.cs` ~559), schema compare (`Compare/SchemaCompareViewModel.cs` ~822), designer (`Designer/TableDesignerViewModel.cs` ~278), rename (`Refactoring/RenameRefactoringViewModel.cs` ~263), security (`Security/SecurityViewModel.cs` ~500), drop tables (`Workspace/WorkspaceViewModel.cs` ~1002). `EditableSourceAnalyzer.Analyze(sql, dialect, schema, columns)` (`src/Squill.Sql/Editing/EditableSourceAnalyzer.cs`, reasons in `EditableSourceReasons.cs`) has no engine gate.
- Per-dialect helpers: `DdlGenerators.For` (throws for an unknown dialect), `DdlGenerators.CanDesign(d) => d != Informix`, `DdlGenerators.UsesTransactionalDdl(d) => d is not (MySql or Oracle)` (`src/Squill.Sql/Ddl/DdlGenerators.cs`); `InformixDdlGenerator` (only `DropTable` works) as precedent. Compare: `CompareEndpoint.cs` (~29) excludes Oracle and Informix; `WorkspaceViewModel` (~533) picks `compare.disabled.<engine>`. Terminal: `TerminalLauncher.cs` (~25) `terminal.notAvailableInformix`. Plans: `Squill.Sql/Plans/PlanEligibility.cs` (~61, 64).

## Design decisions (final)
- `DatabaseDialect.ClickHouse` (XML doc). `ClickHouseDatabaseProvider : IDatabaseProvider` in `Squill.Data.ClickHouse`, registered in both heads; default port 8123.
- New `DdlGenerators.SupportsTransactions(DatabaseDialect d) => d != ClickHouse` (one place). `SqlRunner.BeginScopeAsync` on a dialect without transactions throws `InvalidOperationException` before sending anything (safety net, never reached by the UI); every write path listed above checks first and refuses with UiText `engine.readOnly.clickhouse` ("ClickHouse connections are read-only in SQuilL") before any statement: grid commit, import, data compare sync, schema compare apply, designer, rename, security, drop tables. One shared helper (`ReadOnlyEngine.Reason(DatabaseDialect)` in Presentation, returns the UiText or null) is called at each entry; no write statement is ever sent.
- `EditableSourceAnalyzer` returns a new reason `EngineReadOnly` for ClickHouse (key `query.readOnly.engineReadOnly`, both catalogs), so the grid shows it read-only with that message.
- `DdlGenerators.For(ClickHouse)` -> a `ClickHouseDdlGenerator` like `InformixDdlGenerator` (`DropTable` refused too: read-only); `CanDesign` false; `UsesTransactionalDdl` false. Compare: ClickHouse excluded like Informix (`compare.disabled.clickhouse`). Terminal: not available (`terminal.notAvailableClickHouse`; `clickhouse-client` is out of scope). Plans: not eligible.
- Running statements in the query tab is **not** blocked: a user may still type `INSERT` or `ALTER` and run it (auto-commit, as the engine does), through the normal runner and the production confirmation.
- `docs/adr/0008-engine-parity.md`: a ClickHouse row (read-only engine), and the `-Engine clickhouse` value in the phase 11 verification recipe list if it lists engines.

## Out of scope
- Head tiles, icons and the README (P22-19), the SQL dialect (P22-18), grid editing through `ALTER TABLE ... UPDATE` mutations.

## Tasks
- [ ] Tests first: `ClickHouseProviderTests` (dialect, default port, open through the registry, Docker-gated connect); Presentation tests with a recording fake connection of dialect ClickHouse: each listed write path refuses with the reason and records **no** statement; `EditableSourceAnalyzer` gives `EngineReadOnly`; `DdlGenerators` answers; `ConnectionViewModelTests` default port; profile JSON round trip (`JsonProfileStoreTests`); the enum-loop tests green with the minimal head entries.
- [ ] Implement; UiText keys in both catalogs; XML doc grep.
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` green; the shared `QueryFlowScenario` linked into `Squill.Data.ClickHouse.Tests` (needs a `Squill.Presentation` reference, `ScenarioStubs.cs`) runs read-only steps only: if a step writes, skip it for ClickHouse in the scenario with a reason, never weaken it for other engines.
- [ ] Recipe 2 acceptance on `Squill.slnx` and `Squill.Windows.slnx`; remove the container.

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)); no write path sends a statement on ClickHouse (tests); ADR 0008 row.

## Risks
- Missing a write path: grep every `BeginScopeAsync` caller and list them in the Done notes with their gate.

## Suggested commit message
Register ClickHouse as a read-only engine and gate every write path
