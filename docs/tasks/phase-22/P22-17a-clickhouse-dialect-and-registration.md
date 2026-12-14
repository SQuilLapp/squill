# P22-17a - ClickHouse: dialect, provider registration and the read-only answers

Status: done
Depends on: P22-16

## Goal
Make ClickHouse a `DatabaseDialect` with a provider registered in both heads, and give every per-dialect question a read-only answer: no designer, no transactions, no compare, no terminal, no plan, a read-only grid with its own reason. The write paths are gated in P22-17b, the Docker query-tab scenario and ADR 0008 come in P22-17c, the SQL dialect pieces in P22-18, the real tiles and icons in P22-19.

Exists today (checked in the code at `ac4fa2c`; the first version of this card was written at `14f14d9`):
- `src/Squill.Core/DatabaseDialect.cs`: `PostgreSql, MySql, SqlServer, Sqlite, Oracle, Informix`. Profiles store the dialect as a string (`ProfileJsonContext`, `UseStringEnumConverter = true`).
- Every switch over `DatabaseDialect` has a `_ =>` arm, so a new value compiles but falls into a wrong default: WinUI `src/Squill.App.WinUI/Views/ConnectionEditorFormat.cs` `Badge()` (~28) and `EngineName()` (~43) answer SQLite (`("SL", "Sqlite")`, `"SQLite"`); `src/Squill.Presentation/Home/HomeRecentCardViewModel.cs` (~24, ~34) `""`; `src/Squill.Presentation/Compare/CompareFormat.cs` (~51) `"DB"`; `src/Squill.Presentation/Connections/DBeaverImportViewModel.cs` (~72) `""`; `ConnectionEditorViewModel.DefaultPort` (~296) `null`; `DdlGenerators.For` throws `ArgumentOutOfRangeException`; **`TerminalLauncher.ForProfile` (`src/Squill.Presentation/Terminal/TerminalLauncher.cs` ~25-39) throws `ArgumentOutOfRangeException`** for a dialect it does not know. `SqlTokenizers`, `DataTypeCatalog`, `SqlGrammarGenerator`, `KeywordCompletionProvider`, `FunctionCatalog`, `IdentifierQuoting`, `AliasGenerator` fall back to ANSI or SQLite: P22-18 owns them, leave them.
- Tests that loop over `Enum.GetValues<DatabaseDialect>()`: only `tests/Squill.App.WinUI.Tests/ConnectionEditorFormatTests.cs` (`Engine_tiles_cover_every_dialect_and_add_a_MariaDb_tile`) fails on a new value. `tests/Squill.App.Avalonia.Tests/LayoutOverlapTests.cs` (~124, sets every dialect on the editor window) and `tests/Squill.Sql.Tests/SymbolResolverTests.cs` (~216, `HalfTypedStatements_NeverThrow`) loop too but have no per-engine entry to add. `tests/Squill.App.Avalonia.Tests/EngineIconTests.cs` is a fixed `TheoryData`, not an enum loop (the Avalonia `Controls/EngineIcon.cs` draws nothing when the `Engine<X>Size` resource is missing).
- Composition: `src/Squill.App.WinUI/App.xaml.cs` (~70-75) and `src/Squill.App.Avalonia/App.axaml.cs` (~43-48) `providers.Register(...)`; the `ProjectReference` lists of `src/Squill.App.WinUI/Squill.App.WinUI.csproj` (~25-31) and `src/Squill.App.Avalonia/Squill.App.Avalonia.csproj` (~18-24) have no ClickHouse. `ProviderRegistry` in `src/Squill.Data/ProviderRegistry.cs`. Provider precedent: `src/Squill.Data.Informix/InformixDatabaseProvider.cs` and `tests/Squill.Data.Informix.Tests/InformixProviderTests.cs`.
- `src/Squill.Data.ClickHouse`: `ClickHouseDatabaseConnection.OpenAsync(profile, password, ct)` (port 8123 and database `default` when the profile has none), **no provider class yet**. The connection implements none of the optional interfaces, so `SessionTransaction.IsSupported` (`src/Squill.Presentation/Sessions/SessionTransaction.cs` ~48) is already false (manual mode unavailable) and there is no `IPlanReader`. `PlanEligibility.IsExplainable` (`src/Squill.Sql/Plans/PlanEligibility.cs` ~59-67) lists engines explicitly, so ClickHouse is already not explainable: tests only.
- `tests/Squill.Data.ClickHouse.Tests/ClickHouseFixture.cs` (~24) uses `DatabaseDialect.MySql` as a placeholder dialect.
- DDL (`src/Squill.Sql/Ddl/DdlGenerators.cs`): `For`, `UsesTransactionalDdl(d) => d is not (MySql or Oracle)`, `CanDesign(d) => d != Informix`; precedent `InformixDdlGenerator.cs`. `CanDesign` false already hides or refuses: the designer (`WorkspaceViewModel.AddDesigner` ~849, whose message key `designer.notAvailableInformix` names Informix), the explorer entry (`ExplorerTreeViewModel` ~336), the dump DDL (`SchemaDumpWriter` ~97), rename (`RenameRefactoringViewModel.BuildDdl` ~201).
- Compare: `CompareEndpoint.List` (`src/Squill.Presentation/Compare/CompareEndpoint.cs` ~29) leaves Oracle and Informix out, and both `DataCompareViewModel` (~142) and `SchemaCompareViewModel` (~138) build their sources from it; `WorkspaceViewModel` (~533) picks `compare.disabled.<engine>`.
- Grid: `EditableSourceAnalyzer.Analyze(sql, dialect, schema, columns)` (`src/Squill.Sql/Editing/EditableSourceAnalyzer.cs`), codes in `EditableSourceReasons.cs` (with an `All` list), shown by `QueryTabViewModel` (~653) as `query.readOnly.<code>`. P22-16 never sets `IsPrimaryKey`, so a ClickHouse table already gives `NoPrimaryKey` today; the new reason replaces that misleading message.
- UiText catalogs: `src/Squill.Presentation/Localization/UiTextCatalogEn.cs` and `UiTextCatalogFr.cs` (Informix precedents near ~1293-1300).
- AOT: `eng/aot-warnings.baseline.txt` has no `ClickHouse.Client` line. P22-15 measured `IL2104` and `IL3053` for `ClickHouse.Client` 7.14.0 in a one-off console; referencing the provider from the heads brings them into both head publishes, and `eng/check-aot-warnings.ps1` fails on a warning outside the baseline.

## Design decisions (final)
- `DatabaseDialect.ClickHouse` appended **last** (XML doc: ClickHouse over HTTP, read-only in SQuilL).
- `ClickHouseDatabaseProvider : IDatabaseProvider` (public sealed, XML doc) in `src/Squill.Data.ClickHouse/ClickHouseDatabaseProvider.cs`: `public const int DefaultPort = 8123`; `Dialect => ClickHouse`; `OpenAsync` refuses a profile without a host with `ArgumentException` before any network call, then returns `ClickHouseDatabaseConnection.OpenAsync(...)`. Registered after Informix in both `App` files; `ProjectReference` added to both head csproj files.
- `ConnectionEditorViewModel.DefaultPort`: `ClickHouse => 8123` (Presentation never references a driver, so the literal stays, with a one-line comment naming the HTTP port).
- Minimum display entries, so nothing shows ClickHouse as SQLite: WinUI `ConnectionEditorFormat.Engines` gets `new(DatabaseDialect.ClickHouse)` last, `Badge` `("CH", "Informix")` (borrowed badge style until P22-19), `EngineName` `"ClickHouse"`; `HomeRecentCardViewModel` `"CH"` / `"ClickHouse"`; `CompareFormat` `"CH"`; `DBeaverImportViewModel` `"ClickHouse"`. Avalonia: no tile in this card (P22-19); change nothing there unless `LayoutOverlapTests` fails.
- `DdlGenerators.SupportsTransactions(DatabaseDialect d) => d != DatabaseDialect.ClickHouse` (new, XML doc; the one place that says an engine has no transactions). `UsesTransactionalDdl` false and `CanDesign` false for ClickHouse (update both XML docs). `For(ClickHouse)` returns a new `internal sealed ClickHouseDdlGenerator` (one-line summary) whose `CreateTable`, `Alter` **and** `DropTable` throw `NotSupportedException("ClickHouse connections are read-only in SQuilL.")`.
- `public static class ReadOnlyEngine` in `src/Squill.Presentation/Sessions/ReadOnlyEngine.cs` with `public static string? Reason(DatabaseDialect dialect)`: the UiText `engine.readOnly.clickhouse` for ClickHouse, `null` otherwise (XML doc). Used here by `WorkspaceViewModel.AddDesigner` (`ReadOnlyEngine.Reason(d) ?? UiText.Get("designer.notAvailableInformix")`); P22-17b calls it at every write entry.
- `EditableSourceReasons.EngineReadOnly = "engineReadOnly"` (added to `All`); `EditableSourceAnalyzer.Analyze` returns it first for ClickHouse, before parsing. `MapSource` is unchanged (it also feeds read-only features).
- `CompareEndpoint.List` leaves ClickHouse out (update its XML doc); `WorkspaceViewModel` (~533) answers `compare.disabled.clickhouse` when every session is ClickHouse, like the Oracle and Informix branches.
- `TerminalLauncher.ForProfile`: ClickHouse returns `null` with `terminal.notAvailableClickHouse` before the switch (`clickhouse-client` is out of scope).
- UiText keys, both catalogs (French in the French one): `engine.readOnly.clickhouse` ("ClickHouse connections are read-only in SQuilL."), `query.readOnly.engineReadOnly` ("ClickHouse connections are read-only in SQuilL"), `compare.disabled.clickhouse` ("Schema comparison is not available for ClickHouse"), `terminal.notAvailableClickHouse` ("No terminal is available for ClickHouse.").
- AOT baseline: add the `ClickHouse.Client` lines exactly as `eng/check-aot-warnings.ps1` prints their keys (expected `IL2104 ClickHouse.Client.dll` and `IL3053 ClickHouse.Client.dll`), and only those the publish really prints.
- Running statements in the query tab is **not** blocked: a user may still type `INSERT` or `ALTER` and run it (auto-commit, as the engine does), through the normal runner and the production confirmation.

## Out of scope
- The write-path gates and the `SqlRunner.BeginScopeAsync` safety throw (P22-17b); `QueryFlowScenario` on ClickHouse and the ADR 0008 paragraph (P22-17c); tiles, icons, the Avalonia tile, the connection hint, README (P22-19); the SQL dialect (P22-18); importing ClickHouse profiles from DBeaver (`DBeaverProfileReader` maps no ClickHouse driver; not planned).

## Tasks
- [x] Tests first, see them fail:
  - `tests/Squill.Data.ClickHouse.Tests/ClickHouseProviderTests.cs`: dialect and `DefaultPort` 8123; a profile without a host is refused with `ArgumentException`; Docker-gated: open through a `ProviderRegistry` with the fixture profile, `ServerVersion` not empty, `select 1` returns 1.
  - `ClickHouseFixture.Profile()` uses `DatabaseDialect.ClickHouse`; remove the placeholder comment.
  - `tests/Squill.Platform.Tests/JsonProfileStoreTests.cs`: `SaveAsync_ClickHouseProfile_RoundTrips` (copy of the Informix one).
  - `tests/Squill.Presentation.Tests/Connections/ConnectionViewModelTests.cs`: choosing ClickHouse sets port 8123.
  - `tests/Squill.Sql.Tests`: `SupportsTransactions` false only for ClickHouse; `CanDesign` and `UsesTransactionalDdl` false for ClickHouse; the three `For(ClickHouse)` methods throw `NotSupportedException` (`DdlCreateDropTests.cs` or a new `ClickHouseDdlTests.cs`); `EditableSourceAnalyzerTests`: a plain `select * from t` over a table with a key gives `EngineReadOnly` on ClickHouse and stays editable on PostgreSQL; `Plans/PlanEligibilityTests`: a ClickHouse `select` cannot be explained.
  - `tests/Squill.Presentation.Tests`: `Terminal/TerminalLauncherTests` ClickHouse gives `null` and the reason (no throw); `CompareEndpoint.List` leaves a ClickHouse session out; `ReadOnlyEngine.Reason` is non-null for ClickHouse and null for every other dialect.
  - `tests/Squill.App.WinUI.Tests/ConnectionEditorFormatTests.cs`: `[InlineData(DatabaseDialect.ClickHouse, "CH", "Informix", "ClickHouse")]`.
- [x] Implement; UiText keys in both catalogs; XML doc grep (public members, one-line summary on internal types).
- [x] `rtk bypass dotnet build Squill.Windows.slnx -c Release -warnaserror` and `Squill.slnx` (0 warnings), `rtk bypass dotnet test --solution Squill.slnx -c Release` and the WinUI test project green.
- [x] `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` green (the provider test runs for real).
- [x] AOT: `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI` and `-Head Avalonia`: record the new `ClickHouse.Client` keys in `eng/aot-warnings.baseline.txt`, then both pass with baseline warnings only; start each published exe once and close it. The feature drive is P22-19's (write `not driven (P22-19)` in the Done notes).
- [x] Close everything (`rtk dotnet build-server shutdown`, apps, container).

## Acceptance criteria
- Recipe 2 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the enum-loop tests green; no head shows ClickHouse as SQLite; the terminal no longer throws on ClickHouse; both head AOT checks pass with the baseline.

## Risks
- Until P22-17b lands, a ClickHouse session reached from the WinUI tile is not yet refused on every write path (drop tables would reach `ClickHouseDdlGenerator.DropTable` and throw): implement P22-17b next, nothing in between.
- If the head publish prints a `ClickHouse.Client` warning other than `IL2104` / `IL3053`, or any warning from SQuilL code, stop and report.

## Suggested commit message
Register ClickHouse as a read-only dialect in both heads

## Done notes
- Facts re-checked against the code: all "exists today" items held. One addition: `ConnectionEditorFormat.Engines` also needed `new(DatabaseDialect.ClickHouse)` (the WinUI enum-loop test demands a tile per dialect); no head UI beyond that.
- AOT: both head publishes printed exactly `IL2104` and `IL3053` for `ClickHouse.Client.dll`; both keys added to `eng/aot-warnings.baseline.txt`; both checks pass. Both published exes (separate publishes into a temp folder, since the check script deletes its own) started once, alive after 8 s, then closed; feature drive: not driven (P22-19).
- Docker: `run-docker-tests.ps1 -Engine clickhouse` 24/24 green, container removed by Testcontainers.
- Unverified: the `Squill.Windows.slnx` WinUI tests were run through `dotnet test --project tests/Squill.App.WinUI.Tests` (237 green).
- P22-17b must follow immediately: write paths are not gated yet.
