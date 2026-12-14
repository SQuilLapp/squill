# SQuilL - Architecture note and risks (v0)

## Starting point (2026-10-29)

- SDK: .NET 11.0.100 GA (target chosen by the project owner, see [ADR 0001](adr/0001-target-framework.md)). Design system and mockups: found (shared canvas), tokens extracted to `tokens/squill.tokens.json`.

## Verified stable versions (NuGet)

| Package | Version | Notes |
|---|---|---|
| Avalonia | 12.1.4 | AOT to validate |
| AvaloniaEdit | 12.0.0 (id `Avalonia.AvaloniaEdit`) | Restores and publishes under Avalonia 12.1.4 AOT; tests use Avalonia.Headless 12.1.4 (Avalonia.Headless.XUnit targets a newer xunit.v3 than 4.0.2) |
| Microsoft.WindowsAppSDK | 2.6.4 | WinUI 3 AOT to prove |
| CommunityToolkit.Mvvm | 8.4.2 | |
| Npgsql | 10.0.3 | `NpgsqlSlimDataSourceBuilder` |
| MySqlConnector | 2.6.2 | |
| ClickHouse.Client | 7.14.0 | HTTP driver of `Squill.Data.ClickHouse` (read-only engine, port 8123, plain managed code: nothing to copy at publish); AOT publish measured in [other-engines](poc/other-engines.md) |
| Microsoft.Data.SqlClient | 7.1.1 | High AOT risk |
| Microsoft.Data.Sqlite | 11.0.0 | Pinned in `Directory.Packages.props` (GA; was 11.0.0-rc.3.26522.148 until the GA migration) |
| Antlr4.Runtime.Standard | 4.13.1 | |
| SSH.NET | 2026.0.0 | AOT to validate |
| Testcontainers | 4.16.0 | |
| BenchmarkDotNet | 0.15.8 | |
| xunit.v3 | 4.0.2 | |
| Velopack | 1.2.161 | Installer and auto-update ([ADR 0009](adr/0009-release-and-auto-update.md)) |

## Risks and outcomes

| # | Risk | Severity | Outcome |
|---|---|---|---|
| R1 | SQL editor: LoomEditor (WinUI 3) with AvaloniaEdit as interim on Avalonia, see [ADR 0002](adr/0002-editor-and-terminal-components.md) | High | Mitigated: `ISqlEditor` abstraction; completion, hover and markers work on 100,000 lines without a stall after start-up; SQL grammars cannot be registered in LoomEditor yet, so highlighting uses decorations ([editor report](poc/editor.md)) |
| R2 | WinUI 3 + Native AOT (XAML, MSIX, WinRT) | High | Met: the WinUI head publishes with Native AOT win-x64 without IL2xxx/IL3xxx warnings and is packed with Velopack (`eng/pack-windows.ps1`) |
| R3 | Drivers under AOT: SqlClient, Npgsql, MySqlConnector | High | All compatible; Npgsql, MySqlConnector, SqlClient and SSH.NET verified by publish and startup only, no server available ([AOT driver report](poc/aot-drivers.md)) |
| R4 | 1M-row grid | High | Met: custom-drawn virtualized grid, 4.4 ms (Avalonia) and 2.4 ms (WinUI) average frame ([grid report](poc/grid.md)) |
| R5 | Error-tolerant, multi-dialect SQL parser | Medium | Hand-written parser over per-dialect tokenizers, no ANTLR ([ADR 0003](adr/0003-sql-parser.md)) |
| R6 | Cross-platform secret storage | Medium | DPAPI, libsecret (source-generated P/Invoke) and Keychain stores behind `ISecretStore` ([AOT driver report](poc/aot-drivers.md) covers drivers only; see tasks P2-01 to P2-03 in the [task index](tasks/README.md)) |
| R7 | SSH tunnel under AOT | Medium | SSH.NET compatible (publish and startup only) ([AOT driver report](poc/aot-drivers.md)) |
| R8 | Mockups (15 screens M01-M15) in WinUI 3 and Avalonia | Medium | Workspace shell, connections, results, history, snippets and settings implemented on both heads (tasks P5-04 to P5-11 in the [task index](tasks/README.md)) |
| R9 | Installer and automatic updates (Velopack under Native AOT) | High | Met: `UpdateManager` publishes with 0 IL2xxx/IL3xxx warnings and installs, updates (delta) and uninstalls from a local feed without touching `%APPDATA%\SQuilL`; closed by phase 12: the end-to-end run (pack, silent install, update through a local feed, uninstall) passes with the data directory byte-identical ([verification](verification/release.md)); arm64 is built on CI only and untested locally ([Velopack report](poc/velopack-aot.md), [ADR 0009](adr/0009-release-and-auto-update.md)) |
| R10 | Adding drivers without rebuilding (DBeaver-style) under Native AOT | Medium | A .NET driver cannot be loaded at runtime in a Native AOT process, so no "drop a DLL" route exists. Recommended, owner decides: a generic ODBC provider (driver manager or driver file path, measured in the Informix layer), no generic bridge, no native plugins; third-party code runs with the user's rights, so a confirmation and a source list are required ([ADR 0018](adr/0018-drivers-without-rebuild.md), [P21-15](tasks/phase-21/P21-15-adr-drivers-without-rebuild.md)) |

## Order of work

Done through phase 15 (transactions and production confirmation, see [ADR 0012](adr/0012-transactions-and-production-confirmation.md); the manual checklist of [verification/transactions.md](verification/transactions.md) is still pending), phase 14 (SQL completion, see [ADR 0011](adr/0011-sql-completion.md)), phase 13 (execution plan, see [ADR 0010](adr/0010-execution-plan.md); the manual checklist of [verification/plan.md](verification/plan.md) is still pending), phase 12 (installer and automatic updates, see [ADR 0009](adr/0009-release-and-auto-update.md); the manual checklist of [verification/release.md](verification/release.md) is still pending); phase 11 (engine parity, see [ADR 0008](adr/0008-engine-parity.md); the manual window checks of P11-36 to P11-39 are still pending); phase 10 (localization, see [ADR 0007](adr/0007-localization.md)); phase 9: (visual conformance, see [ADR 0006](adr/0006-visual-conformance.md)); phase 8 and 7 added (schema designer and ER diagram, see [ADR 0004](adr/0004-schema-designer.md); editable data grid, see [ADR 0005](adr/0005-grid-editing.md)); the card list and statuses are in [docs/tasks/README.md](tasks/README.md).

## Engine parity (phase 11)

- **Real servers.** PostgreSQL, MySQL and SQL Server tests run against Testcontainers (`eng/run-docker-tests.ps1` with Podman, real Docker in CI), see [testing](testing.md). Each engine has a report in [docs/verification/](verification/sqlite.md) whose manual checklist is still to be done by the owner.
- **Shared contracts grew.** `IResultReader` (`NextResultAsync`, `Messages`), `IDatabaseConnection.ListDatabasesAsync`, `SchemaSnapshot` (routines, triggers, definitions) and the connection options of `ConnectionProfile`. The support matrix and the unsupported list are in [ADR 0008](adr/0008-engine-parity.md).

## UI text, fonts and profile fields (phases 9 and 10)

- **String catalog.** `UiText` in `Squill.Presentation` serves French or English strings (`UiLanguage`, plurals through `FormatPlural`) from `FrozenDictionary`s built from `UiTextCatalogFr` / `UiTextCatalogEn`; heads reference keys through the `{loc:Text}` markup extension (Avalonia) and `Loc.Key` (WinUI). A test checks that every key used in `src/` exists.
- **Fonts.** JetBrains Mono, Inter and Inter Tight are bundled (OFL) and registered as `SquillFont*` resources in both heads; the type scale, spacing and shadow tokens are generated by `Squill.DesignSystem`.
- **Environment and folder.** `ConnectionProfile` has `Environment` and `Folder` (defaulted, so older profile files load unchanged); they drive the environment pills, tab stripes, status bar block and the folder grouping of the explorer tree.

## Installer and updates (phase 12)

- **Layers.** `Squill.Platform.Updates` holds the update engine (`IUpdateEngine`, the only code that references `Velopack`), the schedule and the state store; `Squill.Presentation.Updates` holds the shared view-model, release notes and banner layout used by both heads. `Squill.Platform.Lifecycle` tracks the last run version (`InstallLifecycle`). Only the WinUI head wires `VelopackApp` and its hooks (`Program.cs`).
- **Version.** One source, `eng/Version.props`; the release tag is `v` + that value, the runtime reads it through the generated `AppVersion`.
- **Data.** The install root is `%LOCALAPPDATA%\SQuilL`; user data stays in `%APPDATA%\SQuilL` and survives updates and uninstall. The maintainer and user guide is [release.md](release.md).

## SQL completion (phase 14)

- **Where.** `Squill.Sql/Completion`: `ISqlCompletionProvider`, `KeywordCompletionProvider`, `SchemaCompletionProvider`, `FunctionCompletionProvider`, `SnippetCompletionProvider`, merged by `CompositeCompletionProvider` ordered by `SortText` (`CompletionOrder`); join logic in `JoinContext`, `TableRelationFinder`, `AliasGenerator`, `JoinConditionText`, `JoinRows`, `OnClauseRows`; text helpers `TableReference`, `IdentifierQuoting`, `KeywordCasing`, `SnippetText`, `CompletionDocumentation`, `CompletionTrigger`.
- **Wiring.** `QueryTabViewModel.SessionCompletionProvider` adds `session.Schema` and the keyword-case setting to each request; `src/Squill.App.Shared/LoomSqlProviders.cs` (linked into both heads) slices the script to the statement under the caret and maps `CompletionItem` to LoomEditor's; `PlainSqlEditor` is the fallback. Decisions, alternatives and known limits: [ADR 0011](adr/0011-sql-completion.md); evidence and manual checklist: [verification/completion.md](verification/completion.md).

## Execution plan (phase 13)

- **Layers.** `Squill.Core/Plans` holds the model (`QueryPlan`, `PlanNode`, `PlanWarning`, `PlanSuggestion`) and `PlanAnalysis` (relative cost, critical nodes, misestimates). `Squill.Data` has the optional `IPlanReader` (the four connections implement it; `ConnectionSession.PlanSupport` exposes it); each driver has an internal `<Driver>PlanReader` and a pure `<Driver>PlanParser`. `Squill.Sql/Plans` has `PlanEligibility` (what may be explained or analyzed). `Squill.Presentation/Plans` has `PlanViewModel`, `PlanTabViewModel` and `PlanLayout`; `QueryTabViewModel` has `ExplainCommand` / `AnalyzeCommand` and `WorkspaceViewModel.Plans` holds the plan tabs. Both heads draw `PlanTabView`, the table, the details panel and the graph canvas.
- **The plan tab** is a workspace tab of its own (one per query tab, closed with it); a plan writes no history entry. Decisions, per-engine mechanisms and known limits: [ADR 0010](adr/0010-execution-plan.md).

## SSH host keys (phase 16)

`Squill.Platform/Ssh` has `IKnownHostsStore` (`JsonKnownHostsStore`, `known-hosts.json`); `SshNetTunnelFactory` trusts a known key, refuses a changed one and asks through `IDialogService.ConfirmSshHostKeyAsync` for an unknown one. Decisions: [ADR 0013](adr/0013-ssh-host-keys.md).

`Squill.Platform/Proxy` forwards a profile's connection through a SOCKS5 or HTTP CONNECT proxy (`ProxySettings`, hand-written handshakes over `Socket`, password in `SecretKeys.ProxySecret`); with SSH configured the proxy carries the SSH connection through SSH.NET instead.

## Grid filter and command palette (phase 17)

`Squill.Presentation/Results` has `FilteredGridDataSource` (the view that `ResultViewModel.DisplayGrid` returns while a filter, search or sort is active), `ResultViewState`, `GridFilter`, `GridSort`, `ColumnValueCounts`, `ColumnMenuViewModel` and `FilterEditorViewModel`; `Squill.Presentation/Palette` has `PaletteViewModel`, `FuzzyMatcher`, `PaletteActionRegistry` and the object, history and line providers. Both heads draw them (`FilterBar`, `ColumnMenu`, `CommandPalette`). Decisions and limits: [ADR 0014](adr/0014-grid-filter-and-command-palette.md).

## Home, compare, sessions, privileges and import (phase 18)

- **Core**: `Squill.Core/Activity` (`ServerSession`, `ActivitySnapshot`, `BlockingEdge`), `Squill.Core/Security` (`RoleInfo`, `ObjectPrivileges`, `PrivilegeChangeSet`), `Squill.Core/Schema/Compare` (`SchemaComparer`, `SchemaComparison`).
- **Sql**: `Squill.Sql/Migration` (`MigrationScriptBuilder`), `Squill.Sql/Security` (`PostgresPrivilegeScript`).
- **Data**: optional capability interfaces `IActivityReader` and `ISecurityReader`, found through the connection (`null` when unsupported); the PostgreSQL, MySQL and SQL Server drivers implement the first, PostgreSQL the second.
- **Presentation**: `Home`, `Compare`, `Activity`, `Security` and `Import` folders hold the view-models (`HomeViewModel`, `SchemaCompareViewModel`, `SessionsMonitorViewModel`, `SecurityViewModel`, `ImportWizardViewModel`) and the pure logic (`LineDiff`, `BlockingChains`, `CsvReader`, `ImportRunner`). Writes go through the statement runner and the production confirmation. Decisions and limits: [ADR 0015](adr/0015-remaining-mockups.md).

## Informix (phase 21)

- **Driver.** No managed Informix driver runs under Native AOT, so `Squill.Data.Informix` is an own `LibraryImport` layer (`OdbcNative`, `OdbcConnection`, `OdbcReader`, schema reader over the system catalogue) straight into IBM's `db2cli64.dll` from `clidriver`, over the server's DRDA listener (choice and measurements: [docs/poc/informix-driver.md](poc/informix-driver.md)). The package `Net.IBM.Data.Db2` is only downloaded by `eng/Clidriver.targets`, which copies its whole `buildTransitive/clidriver` folder (about 125 MB) and the IBM licence texts into `clidriver/` beside the published exe (Windows x64). `ClidriverLocator` resolves it explicitly (`SQUILL_CLIDRIVER` overrides); nothing is installed globally (no registry, no PATH).
- **C runtime locale.** The driver calls `setlocale(LC_ALL, "")` while connecting, which switches the whole process to the user locale; on a French machine WinUI's native `TabView` then formats geometry with decimal commas and throws a `XamlParseException` on the first tab selection. `OdbcApi.DriverConnect` puts the "C" locale back right after the call (regression test `Open_LeavesTheProcessCRuntimeLocaleUntouched`).

## Transactions and production confirmation (phase 15)

- **Layers.** `Squill.Core/Transactions` holds `TransactionMode`, `TransactionState` and `TransactionProbeResult`. `Squill.Sql/Transactions` holds the pure vocabulary: `StatementTraits`, `StatementClassifier`, `TransactionControl`, `TransactionSql` (per-dialect begin, commit, rollback, savepoint). `Squill.Data` has the optional `ITransactionProbe` on `IDatabaseConnection` (the four connections implement it; Oracle does not; the MySQL one always answers unknown). `Squill.Presentation/Sessions` has `SessionTransaction` (`ConnectionSession.Transaction`: mode, state, pending count, journal, `BeginOperation()`) and the savepoint scope of `SqlRunner`; `Squill.Presentation/Safety` has `ProductionGuard`, `ImpactEstimator`, `ProductionRequestBuilder`, `ProductionConfirmationRequest` / `Result`, `TransactionCloseRequest` and `TransactionChoice`.
- **Dialogs.** `IDialogService` gained `ConfirmProductionAsync(ProductionConfirmationRequest)` and `AskTransactionAsync(TransactionCloseRequest)`; both heads implement them (`ProductionConfirmDialog` / `TransactionAskDialog` in WinUI, `ProductionConfirmWindow` / `TransactionAskWindow` in Avalonia) and intercept the window close through `WorkspaceViewModel.PrepareExitAsync`.
- **Rules.** The transaction belongs to the session (the connection), not to the tab; `Manual` mode begins lazily before the first modifying statement; the grid commit and the designer apply use savepoints inside an open transaction. Decisions, the per-engine matrix and known limits: [ADR 0012](adr/0012-transactions-and-production-confirmation.md); evidence and the owner's checklist: [verification/transactions.md](verification/transactions.md).

