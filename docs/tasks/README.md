# Task cards

One card per file, `docs/tasks/phase-<n>/<id>-<slug>.md` (for example `phase-1/P1-01-solution-skeleton.md`), implemented one at a time by the `next-task` skill (`.claude/skills/next-task/`).

## Card format

```
# P1-01 - <title>

Status: todo | in progress | done
Depends on: <card ids, ranges allowed>

## Goal
## Design decisions (final)
## Out of scope
## Tasks (checkboxes)
## Acceptance criteria (extra commands, AOT publish, tests)
## Suggested commit message
```

## Conventions (apply to every card)

- Everything in the repository is English. Shell commands go through `rtk` (`rtk bypass <cmd>` only when the output is unusable).
- Verification: `rtk dotnet build Squill.slnx -c Release -warnaserror` (0 warnings) and `rtk bypass dotnet test --solution Squill.slnx -c Release`. Cards touching the WinUI head use `Squill.Windows.slnx` (created by P5-08) instead. Native AOT cards add `rtk dotnet publish <project> -c Release -r win-x64` with zero IL2xxx/IL3xxx warnings. Never weaken a test or add `NoWarn`/`#pragma warning disable` to get green.
- One card = one commit, signed, followed by a push (see `.claude/skills/next-task/SKILL.md`).
- Never type a version outside `eng/Version.props` (read it through `AppVersion.Current` or `eng/get-version.ps1`).
- Dependency graph (no cycles): `Squill.Core` <- `Squill.Data` <- `Squill.Data.<Driver>`; `Squill.Core` <- `Squill.Sql`; `Squill.Core` <- `Squill.Platform`; `Squill.Presentation` -> Core, Data, Sql, Platform (never a UI framework or a driver package); `Squill.App.*` heads -> Presentation + providers. `Squill.DesignSystem` and `tools/*` stay independent.
- New projects: minimal csproj (target framework, nullable, implicit usings, warnings-as-errors and AOT analyzers come from `Directory.Build.props`; only `OutputType`, `PackageReference` without version after P1-01, `ProjectReference`). Add them to `Squill.slnx` under `/src/`, `/tests/` or `/tools/`.
- Tests: one project per source project, `tests/<Project>.Tests`, copied from `tests/Squill.DesignSystem.Tests/Squill.DesignSystem.Tests.csproj` (xunit.v3, Microsoft.Testing.Platform). Test names `Method_Scenario_Expected`. Tests needing Docker run only when `SQUILL_DOCKER_TESTS=1` (xunit.v3 `[Fact(SkipUnless = ..., SkipType = ...)]`); others must run anywhere.
- Code: file-scoped namespaces, `sealed` by default, XML doc (`<summary>`, plus `<param>`/`<returns>` where they add information) on every public and protected type and member (CS1591 is an error), also on every member declared `public` inside an `internal` type, plus a one-line `<summary>` on every `internal` type (the compiler does not enforce this; check with a grep before each commit), C# 15 idioms, records for data, no reflection (`Activator`, `Type.GetType`, `dynamic`), JSON only through source-generated `JsonSerializerContext`s, SQL NULL is CLR `null`, async methods take a `CancellationToken`.
- NuGet versions come from `docs/architecture.md`; if one does not restore, use the closest version and record it there. Never add a package a card does not name.
- User-visible text goes through `UiText`; see phase 10.
- A card that cannot be done as written (API missing, AOT blocker, absent external checkout) stops with a report and a proposed card fix instead of improvising.

## Index

| Card | Title | Depends on | Status |
|---|---|---|---|
| [P1-01](phase-1/P1-01-central-package-management.md) | Central package management and editorconfig | none | done |
| [P1-02](phase-1/P1-02-ci-workflow.md) | GitHub Actions CI workflow | P1-01 | done |
| [P1-03](phase-1/P1-03-core-connection-profile.md) | Core: dialects and connection profile model | P1-01 | done |
| [P1-04](phase-1/P1-04-core-result-and-schema-model.md) | Core: column, schema and diagnostic models | P1-03 | done |
| [P1-05](phase-1/P1-05-data-contracts.md) | Data: provider contracts and registry | P1-04 | done |
| [P1-06](phase-1/P1-06-sqlite-provider.md) | Data.Sqlite: provider (connect, execute, stream) | P1-05 | done |
| [P1-07](phase-1/P1-07-sqlite-schema.md) | Data.Sqlite: schema reading | P1-06 | done |
| [P1-08](phase-1/P1-08-aot-probe-sqlite.md) | AOT probe for SQLite and the driver report | P1-07 | done |
| [P1-09](phase-1/P1-09-postgres-provider.md) | Data.Postgres: provider and AOT probe | P1-08 | done |
| [P1-10](phase-1/P1-10-postgres-schema.md) | Data.Postgres: schema reading | P1-09 | done |
| [P1-11](phase-1/P1-11-mysql-provider.md) | Data.MySql: provider and AOT probe | P1-10 | done |
| [P1-12](phase-1/P1-12-mysql-schema.md) | Data.MySql: schema reading | P1-11 | done |
| [P1-13](phase-1/P1-13-sqlserver-provider.md) | Data.SqlServer: provider and AOT probe | P1-12 | done |
| [P1-14](phase-1/P1-14-sqlserver-schema.md) | Data.SqlServer: schema reading | P1-13 | done |
| [P2-01](phase-2/P2-01-secret-store-dpapi.md) | Platform: secret store contract, in-memory and DPAPI stores | P1-03 | done |
| [P2-02](phase-2/P2-02-secret-store-libsecret.md) | Platform: libsecret secret store (Linux) | P2-01 | done |
| [P2-03](phase-2/P2-03-secret-store-keychain-factory.md) | Platform: macOS Keychain store and secret store factory | P2-02 | done |
| [P2-04](phase-2/P2-04-paths-and-profile-store.md) | Platform: app paths and JSON profile store | P2-03 | done |
| [P2-05](phase-2/P2-05-ssh-tunnel.md) | Platform: SSH tunnel abstraction and SSH.NET implementation | P2-04 | done |
| [P2-06](phase-2/P2-06-history-snippets-stores.md) | Platform: query history and snippet stores | P2-04 | done |
| [P2-07](phase-2/P2-07-settings-store.md) | Platform: application settings store | P2-06 | done |
| [P3-01](phase-3/P3-01-sql-tokenizer-core.md) | Sql: token model and generic tokenizer | P1-04 | done |
| [P3-02](phase-3/P3-02-tokenizers-postgres-sqlite.md) | Sql: PostgreSQL and SQLite tokenizers | P3-01 | done |
| [P3-03](phase-3/P3-03-tokenizers-mysql-tsql.md) | Sql: MySQL and T-SQL tokenizers | P3-02 | done |
| [P3-04](phase-3/P3-04-statement-splitter.md) | Sql: statement splitter and run-under-cursor | P3-03 | done |
| [P3-05](phase-3/P3-05-parser-decision-and-benchmark.md) | Sql: tokenizer benchmark and parser ADR | P3-04 | done |
| [P3-06](phase-3/P3-06-syntax-tree-and-expression-parser.md) | Sql: syntax tree and expression parser | P3-05 | done |
| [P3-07](phase-3/P3-07-select-parser.md) | Sql: SELECT statement parser | P3-06 | done |
| [P3-08](phase-3/P3-08-dml-ddl-parser.md) | Sql: INSERT, UPDATE, DELETE and CREATE TABLE parsers | P3-07 | done |
| [P3-09](phase-3/P3-09-scope-resolver.md) | Sql: scope analysis at a caret position | P3-08 | done |
| [P3-10](phase-3/P3-10-completion-contracts-keywords.md) | Sql: completion contracts and keyword completion | P3-09 | done |
| [P3-11](phase-3/P3-11-schema-completion.md) | Sql: table and column completion | P3-10 | done |
| [P3-12](phase-3/P3-12-diagnostics-and-hover.md) | Sql: diagnostics and hover | P3-11 | done |
| [P3-13](phase-3/P3-13-functions-and-signature-help.md) | Sql: function catalog, function completion and signature help | P3-12 | done |
| [P3-14](phase-3/P3-14-formatter.md) | Sql: formatter | P3-13, P2-07 | done |
| [P3-15](phase-3/P3-15-highlighter-and-grammars.md) | Sql: highlighter and TextMate grammars | P3-14 | done |
| [P4-01](phase-4/P4-01-mvvm-base-and-services.md) | Presentation: MVVM base and UI service contracts | P3-15, P2-07, P2-05, P1-14 | done |
| [P4-02](phase-4/P4-02-isqleditor-abstraction.md) | Presentation: ISqlEditor and run target resolution | P4-01 | done |
| [P4-03](phase-4/P4-03-connection-editor-vm.md) | Presentation: connection list and editor view-models | P4-01, P2-04 | done |
| [P4-04](phase-4/P4-04-session-service.md) | Presentation: connection sessions | P4-03, P2-05 | done |
| [P4-05](phase-4/P4-05-object-explorer-vm.md) | Presentation: object explorer view-model | P4-04 | done |
| [P4-06](phase-4/P4-06-grid-data-source.md) | Presentation: streaming grid data source and cell formatting | P4-04 | done |
| [P4-07](phase-4/P4-07-query-tab-vm.md) | Presentation: query tab and results view-models | P4-02, P4-06, P2-06 | done |
| [P4-08](phase-4/P4-08-query-parameters.md) | Presentation: query parameter prompt | P4-07 | done |
| [P4-09](phase-4/P4-09-workspace-vm-and-composition.md) | Presentation: workspace view-model and composition root | P4-08, P4-05, P4-03 | done |
| [P4-10](phase-4/P4-10-history-snippets-vm.md) | Presentation: history and snippets view-models | P4-09 | done |
| [P4-11](phase-4/P4-11-result-export.md) | Presentation: result export | P4-06 | done |
| [P4-12](phase-4/P4-12-settings-vm.md) | Presentation: settings view-model | P4-09 | done |
| [P5-01](phase-5/P5-01-avalonia-head-skeleton.md) | Avalonia head: skeleton, tokens and AOT publish | P4-12 | done |
| [P5-02](phase-5/P5-02-avalonia-grid-control.md) | Avalonia head: custom-drawn virtualized grid | P5-01 | done |
| [P5-03](phase-5/P5-03-avalonia-editor.md) | Avalonia head: SQL editor on AvaloniaEdit | P5-02 | done |
| [P5-04](phase-5/P5-04-avalonia-workspace-shell.md) | Avalonia head: workspace shell | P5-03 | done |
| [P5-05](phase-5/P5-05-avalonia-connection-ui.md) | Avalonia head: connection dialog and list | P5-04 | done |
| [P5-06](phase-5/P5-06-avalonia-results-panel.md) | Avalonia head: results panel, selection, copy and export | P5-05, P4-11 | done |
| [P5-07](phase-5/P5-07-avalonia-history-settings-ui.md) | Avalonia head: history, snippets and settings views | P5-06 | done |
| [P5-08](phase-5/P5-08-winui-head-skeleton.md) | WinUI head: skeleton and Native AOT publish | P5-07 | done |
| [P5-09](phase-5/P5-09-winui-plain-editor.md) | WinUI head: plain-text SQL editor | P5-08 | done |
| [P5-10](phase-5/P5-10-winui-grid-win2d.md) | WinUI head: custom-drawn grid on Win2D | P5-09 | done |
| [P5-11](phase-5/P5-11-winui-workspace-shell.md) | WinUI head: workspace shell and connections | P5-10 | done |
| [P5-12](phase-5/P5-12-winui-results-history-settings.md) | WinUI head: results panel, history, snippets and settings | P5-11 | done |
| [P5-13](phase-5/P5-13-loomeditor-integration.md) | WinUI head: LoomEditor integration | P5-12, P3-15 | done |
| [P6-01](phase-6/P6-01-terminal-tab-vm.md) | Presentation: terminal tab view-model | P5-12 | done |
| [P6-02](phase-6/P6-02-loomterminal-integration.md) | Heads: LoomTerminal tabs | P6-01 | done |
| [P6-03](phase-6/P6-03-velopack-packaging.md) | Windows packaging with Velopack and release workflow | P6-02, P1-02 | done |
| [P6-04](phase-6/P6-04-readme-and-user-docs.md) | Project README and build instructions | P6-03 | done |
| [P7-01](phase-7/P7-01-core-schema-model-extension.md) | Core: schema model extension (auto-increment, referential actions, key name) | P1-04 | done |
| [P7-02](phase-7/P7-02-sqlite-schema-extension.md) | Data.Sqlite: read auto-increment and foreign-key actions | P7-01, P1-07 | done |
| [P7-03](phase-7/P7-03-postgres-schema-extension.md) | Data.Postgres: read auto-increment, foreign-key actions and key name | P7-01, P1-10 | done |
| [P7-04](phase-7/P7-04-mysql-schema-extension.md) | Data.MySql: read auto-increment and foreign-key actions | P7-01, P1-12 | done |
| [P7-05](phase-7/P7-05-sqlserver-schema-extension.md) | Data.SqlServer: read identity, foreign-key actions and key name | P7-01, P1-14 | done |
| [P7-06](phase-7/P7-06-core-table-design-model.md) | Core: table design model | P7-01 | done |
| [P7-07](phase-7/P7-07-core-table-diff.md) | Core: table diff into schema operations | P7-06 | done |
| [P7-08](phase-7/P7-08-core-design-validation.md) | Core: table design validation | P7-07 | done |
| [P7-09](phase-7/P7-09-sql-quoting-and-type-catalog.md) | Sql: identifier quoting and data type catalog | P1-04 | done |
| [P7-10](phase-7/P7-10-sql-create-drop-table.md) | Sql: DDL generator contract, CREATE TABLE and DROP TABLE | P7-09, P7-06 | done |
| [P7-11](phase-7/P7-11-sql-alter-postgres.md) | Sql: ALTER TABLE for PostgreSQL | P7-10, P7-07 | done |
| [P7-12](phase-7/P7-12-sql-alter-mysql.md) | Sql: ALTER TABLE for MySQL | P7-10, P7-07 | done |
| [P7-13](phase-7/P7-13-sql-alter-sqlserver.md) | Sql: ALTER TABLE for SQL Server | P7-10, P7-07 | done |
| [P7-14](phase-7/P7-14-sql-alter-sqlite.md) | Sql: ALTER TABLE for SQLite with table rebuild | P7-10, P7-07 | done |
| [P7-15](phase-7/P7-15-presentation-er-model.md) | Presentation: ER model built from a schema snapshot | P7-01, P4-05 | done |
| [P7-16](phase-7/P7-16-presentation-er-layout.md) | Presentation: ER diagram node layout | P7-15 | done |
| [P7-17](phase-7/P7-17-presentation-er-edge-routing.md) | Presentation: ER diagram edge routing | P7-16 | done |
| [P7-18](phase-7/P7-18-platform-diagram-layout-store.md) | Platform: diagram layout store | P2-04 | done |
| [P7-19](phase-7/P7-19-presentation-er-diagram-vm.md) | Presentation: ER diagram view-model | P7-15 ... P7-18, P4-04 | done |
| [P7-20](phase-7/P7-20-presentation-er-svg-export.md) | Presentation: ER diagram SVG export | P7-19 | done |
| [P7-21](phase-7/P7-21-presentation-table-designer-vm.md) | Presentation: table designer view-model | P7-08, P7-10 ... P7-14, P4-04 | done |
| [P7-22](phase-7/P7-22-presentation-workspace-integration.md) | Presentation: workspace integration of designer and diagram tabs | P7-19 ... P7-21, P4-09, P6-01 | done |
| [P7-23](phase-7/P7-23-avalonia-er-diagram.md) | Avalonia head: ER diagram tab | P7-22, P7-20, P5-06 | done |
| [P7-24](phase-7/P7-24-avalonia-table-designer-view.md) | Avalonia head: table designer view | P7-23, P7-21 | done |
| [P7-25](phase-7/P7-25-winui-er-diagram.md) | WinUI head: ER diagram tab | P7-22, P7-20, P5-12 | done |
| [P7-26](phase-7/P7-26-winui-table-designer-view.md) | WinUI head: table designer view | P7-25, P7-21 | done |
| [P7-27](phase-7/P7-27-docs-and-adr.md) | Documentation: schema designer ADR, README and architecture note | P7-24, P7-26, P6-04 | done |
| [P8-01](phase-8/P8-01-core-edit-model.md) | Core: row edit model | P7-01 | done |
| [P8-02](phase-8/P8-02-sql-editable-source-analyzer.md) | Sql: editable source analysis | P8-01, P3-07, P1-04 | done |
| [P8-03](phase-8/P8-03-sql-dml-generator.md) | Sql: INSERT, UPDATE and DELETE generation | P8-01, P7-09 | done |
| [P8-04](phase-8/P8-04-sql-generated-key-readback.md) | Sql: reading generated keys after an INSERT | P8-03 | done |
| [P8-05](phase-8/P8-05-presentation-cell-value-parsing.md) | Presentation: parsing edited cell text into typed values | P4-06 | done |
| [P8-06](phase-8/P8-06-presentation-editable-grid-data-source.md) | Presentation: editable grid data source with pending changes | P8-01, P4-06 | done |
| [P8-07](phase-8/P8-07-presentation-change-set-builder.md) | Presentation: change set and validation | P8-06, P8-01 | done |
| [P8-08](phase-8/P8-08-presentation-statement-runner.md) | Presentation: shared statement runner (refactor of the designer apply flow) | P7-21, P4-04 | done |
| [P8-09](phase-8/P8-09-presentation-edit-committer.md) | Presentation: committing a change set | P8-03, P8-04, P8-07, P8-08 | done |
| [P8-10](phase-8/P8-10-presentation-result-editor-vm.md) | Presentation: result editor view-model | P8-05, P8-06, P8-07, P8-09, P4-01 | done |
| [P8-11](phase-8/P8-11-presentation-grid-edit-controller.md) | Presentation: grid edit controller (shared keyboard and cell-edit logic) | P8-10, P5-06 | done |
| [P8-12](phase-8/P8-12-presentation-query-tab-integration.md) | Presentation: editable results in query tabs | P8-02, P8-10, P8-11, P4-09, P7-22 | done |
| [P8-13](phase-8/P8-13-data-dml-round-trip-tests.md) | Data providers: DML round-trip tests on every dialect | P8-04, P8-08, P1-14 | done |
| [P8-14](phase-8/P8-14-avalonia-grid-editing.md) | Avalonia head: in-place cell editing in the grid | P8-12, P5-06 | done |
| [P8-15](phase-8/P8-15-avalonia-results-edit-toolbar.md) | Avalonia head: edit toolbar, issues and commit | P8-14 | done |
| [P8-16](phase-8/P8-16-winui-grid-editing.md) | WinUI head: in-place cell editing in the grid | P8-12, P5-12 | done |
| [P8-17](phase-8/P8-17-winui-results-edit-toolbar.md) | WinUI head: edit toolbar, issues and commit | P8-16, P8-15 | done |
| [P8-18](phase-8/P8-18-docs-and-adr.md) | Documentation: grid editing ADR, README and architecture note | P8-15, P8-17, P8-13, P7-27 | done |
| [P9-01](phase-9/P9-01-tokens-and-fonts.md) | Design system: font, type scale and missing tokens, bundled fonts | none | done |
| [P9-02](phase-9/P9-02-visual-tooling.md) | Tools: sample data and window capture for visual comparison | none | done |
| [P9-03](phase-9/P9-03-localization-catalog.md) | Presentation: French string catalog | none | done |
| [P9-04](phase-9/P9-04-profile-environment-folder.md) | Core and Platform: connection environment and folder | none | done |
| [P9-05](phase-9/P9-05-avalonia-control-styles.md) | Avalonia head: shared control styles | P9-01, P9-03, P9-02 | done |
| [P9-06](phase-9/P9-06-winui-control-styles.md) | WinUI head: shared control styles | P9-01, P9-03, P9-02 | done |
| [P9-07](phase-9/P9-07-avalonia-window-chrome.md) | Avalonia head: title bar, menu, activity rail and status bar | P9-04, P9-05, P9-02 | done |
| [P9-08](phase-9/P9-08-avalonia-explorer-and-tabs.md) | Avalonia head: object explorer, tab strip and properties panel | P9-07, P9-02 | done |
| [P9-09](phase-9/P9-09-winui-window-chrome.md) | WinUI head: title bar, menu, activity rail and status bar | P9-04, P9-06, P9-02 | done |
| [P9-10](phase-9/P9-10-winui-explorer-and-tabs.md) | WinUI head: object explorer, tab strip and properties panel | P9-09, P9-02 | done |
| [P9-11](phase-9/P9-11-avalonia-editor-toolbar-panels.md) | Avalonia head: query toolbar, editor frame and history panel | P9-08, P9-02 | done |
| [P9-12](phase-9/P9-12-winui-editor-toolbar-panels.md) | WinUI head: query toolbar, editor frame and history panel | P9-10, P9-02 | done |
| [P9-13](phase-9/P9-13-avalonia-results-panel.md) | Avalonia head: results panel chrome, pending-edit banner and export menu | P9-11, P9-02 | done |
| [P9-14](phase-9/P9-14-avalonia-grid-visuals.md) | Avalonia head: grid canvas drawing | P9-13, P9-02 | done |
| [P9-15](phase-9/P9-15-winui-results-panel.md) | WinUI head: results panel chrome, pending-edit banner and export menu | P9-12, P8-17, P9-02 | done |
| [P9-16](phase-9/P9-16-winui-grid-visuals.md) | WinUI head: Win2D grid drawing | P9-15, P8-16, P9-02 | done |
| [P9-17](phase-9/P9-17-avalonia-connection-manager.md) | Avalonia head: connection manager window | P9-04, P9-05, P9-02 | done |
| [P9-18](phase-9/P9-18-winui-connection-manager.md) | WinUI head: connection manager dialog | P9-04, P9-06, P9-02 | done |
| [P9-19](phase-9/P9-19-avalonia-table-designer.md) | Avalonia head: table designer view | P9-08, P9-02 | done |
| [P9-20](phase-9/P9-20-winui-table-designer.md) | WinUI head: table designer view | P9-10, P9-02 | done |
| [P9-21](phase-9/P9-21-avalonia-er-diagram.md) | Avalonia head: ER diagram view | P9-08, P9-02 | done |
| [P9-22](phase-9/P9-22-winui-er-diagram.md) | WinUI head: ER diagram view | P9-10, P9-02 | done |
| [P9-23](phase-9/P9-23-avalonia-settings.md) | Avalonia head: settings window | P9-05, P9-03, P9-02 | done |
| [P9-24](phase-9/P9-24-winui-settings.md) | WinUI head: settings window | P9-06, P9-03, P9-02 | done |
| [P9-25](phase-9/P9-25-docs-and-adr.md) | Documentation: visual conformance ADR, README and architecture note | P9-07 ... P9-24 | done |
| [P9-26](phase-9/P9-26-unified-explorer-tree.md) | Explorer: one tree connection > database > schema > objects | P9-08, P9-10 | done |
| [P9-27](phase-9/P9-27-explorer-folder-counts.md) | Explorer: object counts on schema and folder rows (both heads) | P9-26 | done |
| [P10-01](phase-10/P10-01-platform-language-setting.md) | Platform: language setting | none | done |
| [P10-02](phase-10/P10-02-bilingual-catalog.md) | Presentation: bilingual string catalog (fr and en, plurals, parity tests) | P10-01 | done |
| [P10-03](phase-10/P10-03-string-inventory.md) | Tests: hard-coded string scanner and inventory | none | done |
| [P10-04](phase-10/P10-04-startup-language-and-settings-vm.md) | Presentation: language at startup and in the settings view-model | P10-01, P10-02 | done |
| [P10-05](phase-10/P10-05-avalonia-settings-language.md) | Avalonia head: language choice in the settings window | P10-04 | done |
| [P10-06](phase-10/P10-06-winui-settings-language.md) | WinUI head: language choice in the settings window | P10-04 | done |
| [P10-07](phase-10/P10-07-formatting-culture.md) | Heads and Presentation: number and date formatting follows the language | P10-02 | done |
| [P10-08](phase-10/P10-08-winui-loc-properties.md) | WinUI head: catalog markup for tooltips, headers, titles and menus | P10-02 | done |
| [P10-09](phase-10/P10-09-message-codes.md) | Core and Sql: stable message codes for issues and diagnostics | P10-02 | done |
| [P10-10](phase-10/P10-10-migrate-connections.md) | Migrate strings: connection editor, validation and list | P10-03, P10-04, P10-07, P10-08 | done |
| [P10-11](phase-10/P10-11-migrate-explorer-and-chrome.md) | Migrate strings: explorer, menus, window chrome and tabs | P10-03, P10-04, P10-07, P10-08 | done |
| [P10-12](phase-10/P10-12-migrate-query-and-status.md) | Migrate strings: query tab, parameters, status bar, diagnostics | P10-03, P10-04, P10-07, P10-08, P10-09 | done |
| [P10-13](phase-10/P10-13-migrate-results-and-grid.md) | Migrate strings: results, grid editing and export | P10-03, P10-04, P10-07, P10-08, P10-09 | done |
| [P10-14](phase-10/P10-14-migrate-designer-and-er.md) | Migrate strings: table designer and ER diagram | P10-03, P10-04, P10-07, P10-08, P10-09 | done |
| [P10-15](phase-10/P10-15-migrate-history-snippets-terminal.md) | Migrate strings: history, snippets and terminal | P10-03, P10-04, P10-07, P10-08 | done |
| [P10-16](phase-10/P10-16-migrate-settings-dialogs-errors.md) | Migrate strings: settings, dialogs, errors and leftovers | P10-10 ... P10-15, P10-05, P10-06 | done |
| [P10-17](phase-10/P10-17-enforcement-tests.md) | Tests: completeness guards for localization | P10-16 | done |
| [P10-18](phase-10/P10-18-docs-and-adr.md) | Documentation: localization ADR 0007, README and architecture note | P10-17 | done |
| [P11-01](phase-11/P11-01-podman-test-runner.md) | Podman runner for the Docker-gated tests | none | done |
| [P11-02](phase-11/P11-02-postgres-container-tests.md) | PostgreSQL container tests run and pass | P11-01 | done |
| [P11-03](phase-11/P11-03-mysql-container-tests.md) | MySQL container tests run and pass | P11-01 | done |
| [P11-04](phase-11/P11-04-sqlserver-container-tests.md) | SQL Server container tests run and pass | P11-01 | done |
| [P11-05](phase-11/P11-05-ci-docker-tests.md) | CI runs the Docker-gated tests on Linux | P11-02 ... P11-04 | done |
| [P11-06](phase-11/P11-06-core-connection-options.md) | Core: connection options (TLS, timeouts) | none | done |
| [P11-07](phase-11/P11-07-data-connection-options.md) | Data: apply the connection options in the four providers | P11-06, P11-04 | done |
| [P11-08](phase-11/P11-08-winui-connection-options.md) | WinUI head: connection options in the connection editor | P11-06, P11-07 | done |
| [P11-09](phase-11/P11-09-avalonia-connection-options.md) | Avalonia head: connection options in the connection manager |X|
| [P11-10](phase-11/P11-10-cancel-and-timeout.md) | Cancel and timeout proven on every engine | P11-07 | done |
| [P11-11](phase-11/P11-11-data-multiple-result-sets.md) | Data: multiple result sets and server messages | P11-04 | done |
| [P11-12](phase-11/P11-12-presentation-multiple-results.md) | Presentation: several results and messages per statement | P11-11 | done |
| [P11-13](phase-11/P11-13-winui-multiple-results.md) | WinUI head: result tabs for several sets and a Messages tab | P11-12 | done |
| [P11-14](phase-11/P11-14-avalonia-multiple-results.md) | Avalonia head: result tabs for several sets and a Messages tab | P11-12 | done |
| [P11-15](phase-11/P11-15-core-schema-objects-model.md) | Core: routines, triggers, view definitions and materialized views | none | done |
| [P11-16](phase-11/P11-16-sqlite-schema-objects.md) | Data.Sqlite: triggers and view definitions, SQLite sample schema | P11-15 | done |
| [P11-17](phase-11/P11-17-postgres-schema-objects.md) | Data.Postgres: routines, triggers, view definitions, materialized views | P11-15, P11-02 | done |
| [P11-18](phase-11/P11-18-mysql-schema-objects.md) | Data.MySql: routines, triggers, view definitions | P11-15, P11-03 | done |
| [P11-19](phase-11/P11-19-sqlserver-schema-objects.md) | Data.SqlServer: routines, triggers, view definitions | P11-15, P11-04 | done |
| [P11-20](phase-11/P11-20-presentation-explorer-objects.md) | Presentation: routines, triggers and open definition in the explorer | P11-15 | done |
| [P11-21](phase-11/P11-21-winui-explorer-objects.md) | WinUI head: explorer glyphs and menu for routines, triggers, definitions | P11-20 | done |
| [P11-22](phase-11/P11-22-avalonia-explorer-objects.md) | Avalonia head: explorer glyphs and menu for routines, triggers, definitions | P11-20 | done |
| [P11-23](phase-11/P11-23-data-list-databases.md) | Data: list the databases of a server | P11-02 ... P11-04 | done |
| [P11-24](phase-11/P11-24-presentation-database-switch.md) | Presentation: browse other databases of a connection | P11-23 | done |
| [P11-25](phase-11/P11-25-column-types-read.md) | Column types read and displayed correctly on every engine | P11-02 ... P11-04, P11-16 | done |
| [P11-26](phase-11/P11-26-column-types-edit.md) | Column types edited and written back correctly on every engine | P11-25 | done |
| [P11-27](phase-11/P11-27-sql-corpus-parser-diagnostics.md) | Dialect corpus: parser and diagnostics against real servers | P11-02 ... P11-04 | done |
| [P11-28](phase-11/P11-28-sql-completion-hover-format-dialects.md) | Completion, hover, signature help and formatter per dialect | P11-27, P11-17 ... P11-19 | done |
| [P11-29](phase-11/P11-29-designer-ddl-sqlite.md) | Table designer on SQLite: create and alter matrix | P11-16 | done |
| [P11-30](phase-11/P11-30-designer-ddl-servers.md) | Table designer DDL on PostgreSQL, MySQL and SQL Server | P11-02 ... P11-04 | done |
| [P11-31](phase-11/P11-31-er-diagram-engines.md) | ER diagram on real schemas of every engine | P11-02 ... P11-04, P11-16 | done |
| [P11-32](phase-11/P11-32-export-engines.md) | Result export verified per engine | P11-25 | done |
| [P11-33](phase-11/P11-33-grid-edit-commit-engines.md) | Grid edit and commit through the Presentation layer on every engine | P11-02 ... P11-04, P11-16, P11-26 | done |
| [P11-34](phase-11/P11-34-terminal-engine-clients.md) | Terminal: native client launch per engine | P11-06 | done |
| [P11-35](phase-11/P11-35-ssh-tunnel-containers.md) | SSH tunnel proven against real servers | P11-02 ... P11-04 | done |
| [P11-36](phase-11/P11-36-verify-sqlite.md) | End-to-end verification: SQLite (WinUI first, Avalonia smoke) | P11-10, P11-13, P11-21, P11-25, P11-29, P11-33 | automated done, manual pending |
| [P11-37](phase-11/P11-37-verify-postgres.md) | End-to-end verification: PostgreSQL | P11-36, P11-17, P11-24, P11-27 ... P11-32, P11-35 | automated done, manual pending |
| [P11-38](phase-11/P11-38-verify-mysql.md) | End-to-end verification: MySQL | P11-37, P11-18, P11-24, P11-27 ... P11-32 | automated done, manual pending |
| [P11-39](phase-11/P11-39-verify-sqlserver.md) | End-to-end verification: SQL Server | P11-37, P11-19, P11-24, P11-27 ... P11-32 | automated done, manual pending |
| [P11-40](phase-11/P11-40-docs-and-adr.md) | Documentation: engine parity ADR 0008, README and architecture note | P11-36 ... P11-39 | done |
| [P12-01](phase-12/P12-01-velopack-aot-poc.md) | Velopack under Native AOT: proof of concept and report | none | done |
| [P12-02](phase-12/P12-02-version-source-of-truth.md) | Version: single source of truth, assembly version and AppVersion | none | done |
| [P12-03](phase-12/P12-03-core-semantic-version.md) | Core: semantic version parsing and comparison | P12-02 | done |
| [P12-04](phase-12/P12-04-changelog-and-release-notes.md) | Changelog and release notes extraction | P12-02 | done |
| [P12-05](phase-12/P12-05-pack-script.md) | Pack script: AOT publish and `vpk pack` for a channel | P12-01, P12-02, P12-04 | done |
| [P12-06](phase-12/P12-06-install-lifecycle-and-data-dir.md) | Install lifecycle: first run, update hooks, uninstall, data directory kept | P12-01, P12-02 | done |
| [P12-07](phase-12/P12-07-platform-update-settings.md) | Platform: update settings and persisted update state | P12-03 | done |
| [P12-08](phase-12/P12-08-platform-update-service.md) | Platform: update service (state machine over an engine contract) | P12-03, P12-07 | done |
| [P12-09](phase-12/P12-09-velopack-update-engine.md) | Platform: Velopack update engine (GitHub Releases or local feed) | P12-01, P12-08 | done |
| [P12-10](phase-12/P12-10-presentation-release-notes.md) | Presentation: release notes model (markdown subset) | P12-04 | done |
| [P12-11](phase-12/P12-11-presentation-update-view-model.md) | Presentation: update view-model and composition | P12-06, P12-08, P12-09, P12-10 | done |
| [P12-12](phase-12/P12-12-presentation-settings-about.md) | Presentation: update settings and About view-models | P12-11 | done |
| [P12-13](phase-12/P12-13-winui-settings-about.md) | WinUI head: update rows in the settings window and the About dialog | P12-12, P9-24 | done |
| [P12-14](phase-12/P12-14-winui-update-banner-and-dialog.md) | WinUI head: update notice, release notes and restart to update | P12-13 | done |
| [P12-15](phase-12/P12-15-avalonia-update-ui.md) | Avalonia head: update settings, About, notice and dialog | P12-14, P9-23 | done |
| [P12-16](phase-12/P12-16-release-workflow.md) | Release workflow: tag to GitHub Release | P12-05, P12-01 | done |
| [P12-17](phase-12/P12-17-optional-code-signing.md) | Optional code signing in the pack script and the release workflow | P12-16 | done |
| [P12-18](phase-12/P12-18-windows-arm64.md) | Windows arm64 build and package (conditional) | P12-16, P12-01 | done |
| [P12-19](phase-12/P12-19-verify-install-and-update.md) | End-to-end verification: install, update from N to N+1, uninstall | P12-05, P12-06, P12-09, P12-14, P12-15, P12-16 | done (manual checklist pending the owner) |
| [P12-20](phase-12/P12-20-docs-and-adr.md) | Documentation: release guide, ADR 0009, README and architecture note | P12-17 ... P12-19 | done |
| [P12-21](phase-12/P12-21-avalonia-linux-macos-packaging.md) | Avalonia head: Linux and macOS packaging with Velopack (optional) | P12-15, P12-16, P12-20 | done (not run on Linux/macOS) |
| [P13-01](phase-13/P13-01-core-plan-model.md) | Core: engine-neutral query plan model | none | done |
| [P13-02](phase-13/P13-02-core-plan-analysis.md) | Core: plan analysis (relative cost, severity, warnings) | P13-01 | done |
| [P13-03](phase-13/P13-03-sql-plan-eligibility.md) | Sql: which statements can be explained or analyzed | P13-01 | done |
| [P13-04](phase-13/P13-04-data-plan-contract.md) | Data: plan reader contract | P13-01 | done |
| [P13-05](phase-13/P13-05-sqlite-plan.md) | Data.Sqlite: EXPLAIN QUERY PLAN | P13-02, P13-04 | done |
| [P13-06](phase-13/P13-06-postgres-plan.md) | Data.Postgres: EXPLAIN (FORMAT JSON), estimated and analyze | P13-02, P13-04, P11-02 | done |
| [P13-07](phase-13/P13-07-mysql-plan-estimated.md) | Data.MySql: EXPLAIN FORMAT=JSON (estimated) | P13-02, P13-04, P11-03 | done |
| [P13-08](phase-13/P13-08-mysql-plan-analyze.md) | Data.MySql: EXPLAIN ANALYZE (actual) | P13-07 | done |
| [P13-09](phase-13/P13-09-sqlserver-plan-estimated.md) | Data.SqlServer: SHOWPLAN_XML (estimated) | P13-02, P13-04, P11-04 | done |
| [P13-10](phase-13/P13-10-sqlserver-plan-actual.md) | Data.SqlServer: STATISTICS XML (actual) | P13-09 | done |
| [P13-11](phase-13/P13-11-data-plan-cross-engine.md) | Data: one plan scenario run on every engine | P13-05, P13-06, P13-08, P13-10 | done |
| [P13-12](phase-13/P13-12-presentation-plan-view-model.md) | Presentation: plan view-model (rows, details, summary, text) | P13-02 | done |
| [P13-13](phase-13/P13-13-presentation-plan-layout.md) | Presentation: plan graph layout | P13-12 | done |
| [P13-14](phase-13/P13-14-presentation-explain-commands-and-tab.md) | Presentation: Expliquer / Analyser commands and the plan tab | P13-03, P13-04, P13-12, P13-13 | done |
| [P13-15](phase-13/P13-15-winui-plan-host-and-toolbar.md) | WinUI head: Expliquer and Analyser buttons, plan tab host, tab strip, status bar | P13-14, P9-12 | done |
| [P13-16](phase-13/P13-16-winui-plan-table-and-details.md) | WinUI head: plan table, details panel and warnings | P13-15 | done |
| [P13-17](phase-13/P13-17-winui-plan-graph.md) | WinUI head: plan graph canvas | P13-13, P13-16 | done |
| [P13-18](phase-13/P13-18-avalonia-plan-host-and-toolbar.md) | Avalonia head: Expliquer and Analyser buttons, plan tab host, tab strip, status bar | P13-14, P13-15, P9-11 | done |
| [P13-19](phase-13/P13-19-avalonia-plan-table-and-details.md) | Avalonia head: plan table, details panel and warnings | P13-16, P13-18 | done |
| [P13-20](phase-13/P13-20-avalonia-plan-graph.md) | Avalonia head: plan graph canvas | P13-17, P13-19 | done |
| [P13-21](phase-13/P13-21-verify-plan.md) | End-to-end verification: execution plan on the four engines | P13-11, P13-17, P13-20 | automated done, manual pending |
| [P13-22](phase-13/P13-22-docs-and-adr.md) | Documentation: execution plan ADR 0010, README and architecture note | P13-21 | done |
| [P14-01](phase-14/P14-01-sql-completion-item-fields.md) | Sql: filter text, documentation and snippet flag on completion items | none | done |
| [P14-02](phase-14/P14-02-heads-map-completion-fields.md) | Heads: map the new completion fields to LoomEditor and the plain editor | P14-01 | done |
| [P14-03](phase-14/P14-03-sql-schema-qualified-tables.md) | Sql: tables outside the default schema are inserted qualified | none | done |
| [P14-04](phase-14/P14-04-sql-join-context.md) | Sql: join context at the caret (kind, left sources, existing condition) | none | done |
| [P14-05](phase-14/P14-05-sql-table-relations.md) | Sql: relations between a new table and the tables already in the FROM list | P14-04 | done |
| [P14-06](phase-14/P14-06-sql-alias-generator.md) | Sql: alias generation | none | done |
| [P14-07](phase-14/P14-07-sql-join-condition-text.md) | Sql: the text of a join condition | P14-05, P14-06 | done |
| [P14-08](phase-14/P14-08-sql-join-rows-in-table-popup.md) | Sql: picking a table after JOIN generates the ON condition | P14-01, P14-03 ... P14-07 | done |
| [P14-09](phase-14/P14-09-sql-on-clause-proposals.md) | Sql: conditions proposed inside an ON clause follow the same rules | P14-05, P14-07, P14-08 | done |
| [P14-10](phase-14/P14-10-popup-opens-after-space.md) | Sql and heads: the popup opens by itself after FROM / JOIN and a space | P14-02, P14-08 | done |
| [P14-11](phase-14/P14-11-sql-qualify-ambiguous-columns.md) | Sql: a column shared by two tables is inserted qualified | P14-01, P14-04 | done |
| [P14-12](phase-14/P14-12-sql-ranking.md) | Sql: ranking by relevance (keys first, tables already used, related tables) | P14-08, P14-09 | done |
| [P14-13](phase-14/P14-13-sql-dialect-join-keywords.md) | Sql: join and clause keywords that exist on the engine and make sense at the caret | P14-09 | done |
| [P14-14](phase-14/P14-14-completion-session-functions-and-keyword-case.md) | Sql and Presentation: functions in the popup and the keyword-case setting | P14-07, P14-13 | done |
| [P14-15](phase-14/P14-15-sql-item-documentation.md) | Sql: documentation text for tables, columns, aliases, functions and join rows | P14-02, P14-08, P14-09 | done |
| [P14-16](phase-14/P14-16-sql-statement-snippets.md) | Sql: statement snippets with tab stops | P14-01, P14-02, P14-14 | done |
| [P14-17](phase-14/P14-17-data-join-completion-on-every-engine.md) | Data: generated join conditions run on every engine | P14-08, P14-09, P14-11 | done |
| [P14-18](phase-14/P14-18-verify-completion.md) | End-to-end verification: completion through the query tab, and the manual checklist | P14-08 ... P14-17 | automated done, manual pending |
| [P14-19](phase-14/P14-19-docs-and-adr.md) | Documentation: completion ADR 0011, README and architecture note | P14-18 | done |
| [P15-01](phase-15/P15-01-sql-statement-traits.md) | Sql: statement traits (read-only, data, schema, destructive, transaction control) | none | done |
| [P15-02](phase-15/P15-02-sql-transaction-text.md) | Sql: transaction statement text and savepoints per dialect | none | done |
| [P15-03](phase-15/P15-03-core-data-transaction-contract.md) | Core and Data: transaction model and probe contract | none | done |
| [P15-04](phase-15/P15-04-sqlite-transactions.md) | Data.Sqlite: transaction probe and the shared engine scenario | P15-02, P15-03 | done |
| [P15-05](phase-15/P15-05-postgres-transactions.md) | Data.Postgres: transaction probe and engine proof | P15-04, P11-02 | done |
| [P15-06](phase-15/P15-06-mysql-transactions.md) | Data.MySql: transaction probe, implicit commit proof | P15-04, P11-03 | done |
| [P15-07](phase-15/P15-07-sqlserver-transactions.md) | Data.SqlServer: transaction probe and engine proof | P15-04, P11-04 | done |
| [P15-08](phase-15/P15-08-presentation-session-transaction.md) | Presentation: the session transaction (mode, state, pending count, journal) | P15-01, P15-02, P15-03 | done |
| [P15-09](phase-15/P15-09-presentation-short-transactions-and-plans.md) | Presentation: grid commit, designer apply, schema refresh and plans inside an open transaction | P15-08 | done |
| [P15-10](phase-15/P15-10-presentation-query-tab-transactions.md) | Presentation: transactions in the query tab (run path, Valider, Annuler, mode) | P15-08, P15-09 | done |
| [P15-11](phase-15/P15-11-presentation-impact-estimate.md) | Presentation: estimated impact of a modifying statement | P15-01 | done |
| [P15-12](phase-15/P15-12-presentation-production-confirmation.md) | Presentation: production confirmation contract, guard, Run and Valider | P15-10, P15-11 | done |
| [P15-13](phase-15/P15-13-presentation-production-grid-and-designer.md) | Presentation: production confirmation for the grid commit and the designer apply | P15-09, P15-12 | done |
| [P15-14](phase-15/P15-14-presentation-close-disconnect-exit.md) | Presentation: open transaction on tab close, disconnect, mode switch and exit | P15-10, P15-12 | done |
| [P15-15](phase-15/P15-15-winui-transaction-toolbar-and-status.md) | WinUI head: transaction toolbar group and status bar segment | P15-10, P15-14, P9-12 | done |
| [P15-16](phase-15/P15-16-winui-production-dialogs-and-closing.md) | WinUI head: production confirmation dialog, transaction question, window closing | P15-12, P15-14, P15-15 | done |
| [P15-17](phase-15/P15-17-avalonia-transaction-toolbar-and-status.md) | Avalonia head: transaction toolbar group and status bar segment | P15-15 | done |
| [P15-18](phase-15/P15-18-avalonia-production-dialogs-and-closing.md) | Avalonia head: production confirmation window, transaction question, window closing | P15-16, P15-17 | done |
| [P15-19](phase-15/P15-19-verify-transactions.md) | End-to-end verification: transactions and production confirmation on the four engines | P15-07, P15-09, P15-11, P15-13, P15-14, P15-16, P15-18 | automated done, manual pending |
| [P15-20](phase-15/P15-20-docs-and-adr.md) | Documentation: transactions ADR 0012, README and architecture note | P15-19 | done |
| [P16-01](phase-16/P16-01-diagnostics-off-the-ui-thread.md) | Presentation: SQL diagnostics debounced and computed off the UI thread | none | done |
| [P16-02](phase-16/P16-02-sql-formatter-splitter-leftovers.md) | Sql: formatter select modifiers and glued custom delimiters | none | done |
| [P16-03](phase-16/P16-03-sqlite-designer-trigger-warning.md) | Table designer: warn when a SQLite trigger names a renamed or dropped column | none | done |
| [P16-04](phase-16/P16-04-platform-ssh-known-hosts.md) | Platform: SSH host keys are checked and remembered | none | done |
| [P16-05](phase-16/P16-05-presentation-ssh-host-key-prompt.md) | Presentation: the host key question and the host key errors | P16-04 | done |
| [P16-06](phase-16/P16-06-winui-ssh-host-key-dialog.md) | WinUI head: SSH host key dialog | P16-05 | done |
| [P16-07](phase-16/P16-07-avalonia-ssh-host-key-dialog.md) | Avalonia head: SSH host key dialog | P16-06 | done |
| [P16-08](phase-16/P16-08-docs-and-adr.md) | Documentation: SSH host keys ADR 0013, changelog correction and README | P16-01 ... P16-07 | done |
| [P17-01](phase-17/P17-01-presentation-grid-filter-model.md) | Presentation: grid filter model and matching | none | done |
| [P17-02](phase-17/P17-02-presentation-grid-sort-and-value-counts.md) | Presentation: grid sort and column value counts | P17-01 | done |
| [P17-03](phase-17/P17-03-presentation-filtered-grid-view.md) | Presentation: the filtered and sorted grid view (risky) | P17-01, P17-02 | done |
| [P17-04](phase-17/P17-04-presentation-result-view-state.md) | Presentation: filter, search and sort state on the result (risky) | P17-03 | done |
| [P17-05](phase-17/P17-05-presentation-column-menu-and-filter-editor.md) | Presentation: column menu and filter editor view-models | P17-02, P17-04 | done |
| [P17-06](phase-17/P17-06-winui-filter-bar-search-and-footer.md) | WinUI head: filter bar, search box and footer | P17-04, P17-05, P9-15 | done |
| [P17-07](phase-17/P17-07-winui-header-marks-and-column-menu.md) | WinUI head: header marks and the column menu in the Win2D grid | P17-06 | done |
| [P17-08](phase-17/P17-08-avalonia-filter-bar-search-and-footer.md) | Avalonia head: filter bar, search box and footer | P17-06 | done |
| [P17-09](phase-17/P17-09-avalonia-header-marks-and-column-menu.md) | Avalonia head: header marks and the column menu | P17-07, P17-08 | done |
| [P17-10](phase-17/P17-10-presentation-fuzzy-matcher-and-query-modes.md) | Presentation: palette fuzzy matcher and query modes | none | done |
| [P17-11](phase-17/P17-11-presentation-palette-items-and-actions.md) | Presentation: palette items and the action registry | P17-10 | done |
| [P17-12](phase-17/P17-12-presentation-palette-objects-provider.md) | Presentation: palette objects provider (risky) | P17-11 | done |
| [P17-13](phase-17/P17-13-presentation-palette-history-and-line.md) | Presentation: palette history and go-to-line providers | P17-11 | done |
| [P17-14](phase-17/P17-14-presentation-palette-view-model.md) | Presentation: the palette view-model | P17-12, P17-13 | done |
| [P17-15](phase-17/P17-15-winui-command-palette.md) | WinUI head: the command palette overlay (risky) | P17-14, P9-09 | done |
| [P17-16](phase-17/P17-16-avalonia-command-palette.md) | Avalonia head: the command palette overlay (risky) | P17-15 | done |
| [P17-17](phase-17/P17-17-verify-grid-filter-and-palette.md) | End-to-end verification: grid filter and command palette | P17-09, P17-16 | automated done, manual pending |
| [P17-18](phase-17/P17-18-docs-and-adr.md) | Documentation: grid filter and palette ADR 0014, changelog and README | P17-17 | done |
| [P17-19](phase-17/P17-19-winui-column-menu-crash.md) | WinUI column menu crash and crash log | P17-18 | done |
| [P18-01](phase-18/P18-01-platform-recent-connections-and-home-settings.md) | Platform: recent connections and home settings | none | done |
| [P18-02](phase-18/P18-02-presentation-home-view-model.md) | Presentation: the home view-model | P18-01 | done |
| [P18-03](phase-18/P18-03-winui-home-page.md) | WinUI head: the home page | P18-02 | done |
| [P18-04](phase-18/P18-04-avalonia-home-page.md) | Avalonia head: the home page | P18-03 | done |
| [P18-05](phase-18/P18-05-core-schema-comparison.md) | Core: schema comparison model | none | done |
| [P18-06](phase-18/P18-06-sql-migration-script.md) | Sql: migration script generation | P18-05 | done |
| [P18-07](phase-18/P18-07-presentation-line-diff.md) | Presentation: line diff for the side-by-side DDL | none | done |
| [P18-08](phase-18/P18-08-presentation-schema-compare-tab.md) | Presentation: schema compare view-model and tab (risky) | P18-05 ... P18-07, P18-02 | done |
| [P18-09](phase-18/P18-09-winui-schema-compare-view.md) | WinUI head: the schema compare view | P18-08, P9-10 | done |
| [P18-10](phase-18/P18-10-avalonia-schema-compare-view.md) | Avalonia head: the schema compare view | P18-09 | done |
| [P18-11](phase-18/P18-11-data-activity-contract-and-postgres.md) | Data: server activity contract and PostgreSQL reader | none | done |
| [P18-12](phase-18/P18-12-data-activity-mysql-sqlserver.md) | Data: activity readers for MySQL and SQL Server | P18-11 | done |
| [P18-13](phase-18/P18-13-presentation-sessions-monitor.md) | Presentation: sessions and locks monitor (risky) | P18-11, P18-12, P18-02 | done |
| [P18-14](phase-18/P18-14-winui-sessions-monitor-view.md) | WinUI head: the sessions and locks view | P18-13, P9-10 | done |
| [P18-15](phase-18/P18-15-avalonia-sessions-monitor-view.md) | Avalonia head: the sessions and locks view | P18-14 | done |
| [P18-16](phase-18/P18-16-core-privileges-model.md) | Core: role and privilege model | none | done |
| [P18-17](phase-18/P18-17-data-postgres-roles-and-privileges.md) | Data.Postgres: read roles and privileges | P18-16 | done |
| [P18-18](phase-18/P18-18-sql-grant-revoke-script.md) | Sql: GRANT and REVOKE script | P18-16 | done |
| [P18-19](phase-18/P18-19-presentation-security-tab.md) | Presentation: the security tab (risky) | P18-16 ... P18-18, P18-02 | done |
| [P18-20](phase-18/P18-20-winui-security-view.md) | WinUI head: the security view | P18-19, P9-10 | done |
| [P18-21](phase-18/P18-21-avalonia-security-view.md) | Avalonia head: the security view | P18-20 | done |
| [P18-22](phase-18/P18-22-presentation-csv-reader.md) | Presentation: CSV reader and preview | none | done |
| [P18-23](phase-18/P18-23-presentation-import-mapping.md) | Presentation: import column mapping and value conversion | P18-22 | done |
| [P18-24](phase-18/P18-24-presentation-import-runner.md) | Presentation: the import runner (risky) | P18-23 | done |
| [P18-25](phase-18/P18-25-presentation-import-wizard.md) | Presentation: the import wizard view-model | P18-22 ... P18-24, P18-02 | done |
| [P18-26](phase-18/P18-26-winui-import-wizard.md) | WinUI head: the import wizard window | P18-25, P9-18 | done |
| [P18-27](phase-18/P18-27-avalonia-import-wizard.md) | Avalonia head: the import wizard window | P18-26 | done |
| [P18-28](phase-18/P18-28-verify-m05-m13-captures.md) | Verification: M05 and M13 captures and the phase 17 checklist | none | done |
| [P18-29](phase-18/P18-29-winui-explorer-metrics.md) | WinUI head: explorer metrics and environment pills | none | done |
| [P18-30](phase-18/P18-30-inline-query-parameters-panel.md) | Query parameters panel under the editor (both heads) | none | done |
| [P18-31](phase-18/P18-31-verify-new-screens.md) | Verification: the five new screens against their mockups | P18-04, P18-10, P18-15, P18-21, P18-27 | done |
| [P18-32](phase-18/P18-32-docs-and-adr.md) | Documentation: ADR 0015, changelog and README | P18-28 ... P18-31 | done |
| [P18-33](phase-18/P18-33-mysql-compare-schema.md) | Schema compare between two MySQL databases (default schema instead of database name) | P18-31 | done |
| [P18-34](phase-18/P18-34-avalonia-status-bar-thread.md) | Avalonia status bar: refresh only on the UI thread | P18-31 | done |
| [P19-01](phase-19/P19-01-sql-quote-reserved-words.md) | Sql: quote names that are keywords of the dialect (completion, GRANT script) | none | done |
| [P19-02](phase-19/P19-02-presentation-events-on-ui-thread.md) | Presentation: raise view-model events on the UI thread | none | done |
| [P19-03](phase-19/P19-03-stabilize-test-run.md) | Stabilize the full test run (timing tests) | none | done |
| [P19-04](phase-19/P19-04-presentation-winui-rows-cut-notice.md) | Say when the sessions and privileges lists are cut (Presentation, WinUI) | none | done |
| [P19-05](phase-19/P19-05-avalonia-rows-cut-notice.md) | Say when the sessions and privileges lists are cut (Avalonia) | P19-04 | done |
| [P19-06](phase-19/P19-06-aot-warning-guard.md) | Guard the AOT publish against new trim and AOT warnings | none | done |
| [P19-07](phase-19/P19-07-capture-window-reliable.md) | Capture-Window captures the window, not the desktop | none | done |
| [P19-08](phase-19/P19-08-verification-scenario-script.md) | One script that prepares the data of the verification checklists | none | done |
| [P19-09](phase-19/P19-09-winui-new-screens-sqlite.md) | WinUI: M01, M09 and M10 against their mockups | P19-07, P19-08 | done |
| [P19-10](phase-19/P19-10-winui-sessions-privileges-postgres.md) | WinUI: M11 and M12 on a PostgreSQL container | P19-07, P19-08 | done |
| [P19-11](phase-19/P19-11-avalonia-new-screens.md) | Avalonia: M01, M09, M10, M11 and M12 | P19-09, P19-10 | done |
| [P19-12](phase-19/P19-12-winui-transactions-plan-dark-english.md) | WinUI: transactions, production dialog and plan, dark and English | P19-07, P19-08 | done |
| [P19-13](phase-19/P19-13-winui-completion-grid-palette-designer-er.md) | WinUI: completion, grid filter, palette, designer, ER, control states | P19-07, P19-08 | partial (dark grid filter only) |
| [P19-14](phase-19/P19-14-avalonia-transactions-plan-dark-english.md) | Avalonia: transactions, production dialog and plan | P19-12 | done |
| [P19-15](phase-19/P19-15-avalonia-completion-grid-palette-designer-er.md) | Avalonia: completion, grid filter, palette, designer, ER | P19-13 | partial (dark, fr; see card) |
| [P19-16](phase-19/P19-16-docs-and-adr.md) | Docs, ADR 0016 and changelog for phase 19 | P19-01 ... P19-15 | done |
| [P19-17](phase-19/P19-17-winui-home-mockup-gaps.md) | WinUI: close the home page gaps found against M01 | P19-09 | done |
| [P19-18](phase-19/P19-18-winui-sessions-privileges-gaps.md) | WinUI: close the sessions and privileges gaps found against M11 and M12 | P19-10 | done |
| [P19-19](phase-19/P19-19-avalonia-home-mockup-gaps.md) | Avalonia: close the home page gaps found against M01 | P19-11 | done |
| [P19-20](phase-19/P19-20-winui-light-theme-and-production-dialog.md) | WinUI: light theme with a dark system theme, production dialog frame | P19-12 | partial |
| [P20-01](phase-20/P20-01-window-driver-tool.md) | A reusable tool to drive the app windows (UI Automation and keys) | none | done |
| [P20-02](phase-20/P20-02-winui-theme-brush-lookups.md) | WinUI: remaining brush lookups follow the chosen theme, with a guard test | none | done |
| [P20-03](phase-20/P20-03-postgres-verification-scenario.md) | A PostgreSQL container with the data of the verification passes | none | partial |
| [P20-04](phase-20/P20-04-sql-table-drop-plan.md) | Sql: order of a multi-table drop and the tables that block it | none | done |
| [P20-05](phase-20/P20-05-presentation-drop-tables-flow.md) | Presentation: one drop flow for one or many tables (runner, transaction, production confirmation) | P20-04 | done |
| [P20-06](phase-20/P20-06-presentation-explorer-multi-selection.md) | Presentation: explorer selection of several tables and the drop command | P20-05 | done |
| [P20-07](phase-20/P20-07-winui-explorer-multi-select.md) | WinUI: select several tables in the explorer and drop them | P20-06 | done |
| [P20-08](phase-20/P20-08-avalonia-explorer-multi-select.md) | Avalonia: select several tables in the explorer and drop them | P20-06, P20-07 | done |
| [P20-09](phase-20/P20-09-multi-drop-engine-proofs.md) | Multi-table drop proved on SQLite, PostgreSQL, MySQL and SQL Server | P20-04 | done |
| [P20-10](phase-20/P20-10-winui-compare-import-home-drive.md) | WinUI: drive schema compare (M09), import wizard (M10), home persistence | P20-01 | partial |
| [P20-11](phase-20/P20-11-winui-grid-filter-palette-drive.md) | WinUI: finish the grid filter and palette checklists (dark, English, keys) | P20-01, P20-02 | partial |
| [P20-12](phase-20/P20-12-winui-completion-popup-drive.md) | WinUI: drive the completion popup, investigate the stuck single-entry popup | P20-01 | partial |
| [P20-13](phase-20/P20-13-winui-designer-er-states-drive.md) | WinUI: drive the designer (M07), the ER diagram (M08) and control states | P20-01 | partial |
| [P20-14](phase-20/P20-14-winui-postgres-screens-drive.md) | WinUI: see the PostgreSQL fixes, drive privileges, sessions, plan rows | P20-01, P20-03 | partial |
| [P20-15](phase-20/P20-15-winui-light-theme-production-dialog-drive.md) | WinUI: light theme over a dark system, production dialog, transaction leftovers | P20-01, P20-02 | partial |
| [P20-16](phase-20/P20-16-avalonia-compare-import-drive.md) | Avalonia: drive schema compare (M09) and the import wizard (M10) | P20-10 | partial |
| [P20-17](phase-20/P20-17-avalonia-postgres-screens-drive.md) | Avalonia: drive privileges (M11), sessions (M12), PostgreSQL plan rows | P20-14 | partial |
| [P20-18](phase-20/P20-18-avalonia-grid-filter-palette-completion-drive.md) | Avalonia: finish grid filter, palette and completion passes | P20-11, P20-12 | partial |
| [P20-19](phase-20/P20-19-avalonia-designer-er-states-drive.md) | Avalonia: drive the designer (M07), the ER diagram (M08) and pointer states | P20-13 | partial |
| [P20-20](phase-20/P20-20-avalonia-transactions-home-drive.md) | Avalonia: transactions, production dialog, plan tab and home page leftovers | P20-15 | partial |
| [P20-22](phase-20/P20-22-winui-designer-cell-text-dim-when-edited.md) | WinUI: designer name cell text is dim once edited (dark) | P20-13 | done |
| [P20-23](phase-20/P20-23-designer-sqlite-fresh-open-reports-changes.md) | Designer: an untouched SQLite table already reports changes (rebuild script, enabled `Appliquer`) | P20-19 | done |
| [P20-21](phase-20/P20-21-docs-adr-and-multi-delete-checklist.md) | Docs, ADR 0017, changelog and the multi-delete checklist for the owner | P20-01 ... P20-20 | done |
| [P20-24](phase-20/P20-24-explorer-visibility-model.md) | Platform and Presentation: what the explorer shows, per level, with wildcard patterns | none | done |
| [P20-25](phase-20/P20-25-presentation-explorer-visibility-levels.md) | Presentation: the explorer hides databases, schemas and tables, `n of m` badges | P20-24 | done |
| [P20-26](phase-20/P20-26-presentation-explorer-filter-popup.md) | Presentation: the explorer filter popup view-model | P20-25 | done |
| [P20-27](phase-20/P20-27-winui-explorer-filter-popup.md) | WinUI: `n of m` badges in the explorer and the filter popup | P20-26 | done |
| [P20-28](phase-20/P20-28-avalonia-explorer-filter-popup.md) | Avalonia: badges, the filter popup, removal of the old table dialog | P20-26, P20-27 | done |
| [P20-29](phase-20/P20-29-winui-resizable-explorer-filter-popup.md) | WinUI: resizable explorer filter popup (corner grip, size kept for the session, kept inside the window) | P20-27, P20-28 | done |
| [P20-30](phase-20/P20-30-avalonia-resizable-explorer-filter-popup.md) | Avalonia: resizable explorer filter popup | P20-28, P20-29 | done |
| [P20-31](phase-20/P20-31-winui-grid-single-line-cell-preview.md) | WinUI: grid cells show a single-line, capped preview of long and multi-line values (shared `CellText.Preview`) | none | done |
| [P20-32](phase-20/P20-32-avalonia-grid-single-line-cell-preview.md) | Avalonia: grid cells show a single-line, capped preview | P20-31 | done |
| [P20-33](phase-20/P20-33-presentation-long-paste-off-ui-thread.md) | Presentation: a long paste does its heavy work off the UI thread (measure, threshold, one change per grid paste) | P20-31, P20-40 | done |
| [P20-34](phase-20/P20-34-winui-long-paste-progress.md) | WinUI: a `Pasting…` popup with an indeterminate bar during a long paste | P20-33, P20-40 | done |
| [P20-35](phase-20/P20-35-avalonia-long-paste-progress.md) | Avalonia: a `Pasting…` popup with an indeterminate bar during a long paste | P20-32, P20-33, P20-34 | done |
| [P20-36](phase-20/P20-36-presentation-refresh-last-run-in-place.md) | Presentation: refresh the last run of a query tab in place (no prompt, no history, results swapped with their view kept) | P20-33 | done |
| [P20-37](phase-20/P20-37-presentation-auto-refresh-interval.md) | Presentation: the auto-refresh interval of a query tab (timer, pause rules, `Custom...`, keys) | P20-36 | done |
| [P20-38](phase-20/P20-38-winui-auto-refresh-button.md) | WinUI: the auto-refresh clock button and its menu, scroll and widths kept across a refresh | P20-37 | done |
| [P20-39](phase-20/P20-39-avalonia-auto-refresh-button.md) | Avalonia: the auto-refresh clock button and its menu, README and changelog | P20-37, P20-38 | done |
| [P20-40](phase-20/P20-40-grid-editor-keeps-multi-line-paste.md) | Grid: the in-place cell editor keeps a pasted multi-line text whole (both heads; read-only one-line preview, exact value) | P20-31 | done |
| [P20-41](phase-20/P20-41-preview-pane-apply-stores-shown-text.md) | Preview pane: `Appliquer` stores the text shown with `\n` line breaks, an untouched text changes nothing (both heads) | P20-40, P20-33 | done |
| [P20-42](phase-20/P20-42-winui-preview-pane-follows-theme.md) | WinUI: the preview pane follows the theme (light theme drew it dark), guard against unrepainted element-less brushes | P20-40 | done |
| [P20-43](phase-20/P20-43-preview-pane-caps-long-text.md) | Preview pane: a very long value no longer freezes the UI thread (shown text capped, notice, `Show all`, copy and apply keep the whole value; both heads, measured AOT drive) | P20-33, P20-41, P20-42 | done |
| [P21-01](phase-21/P21-01-mariadb-container-verification.md) | MariaDB: container tests and the dialect differences | none | done |
| [P21-02](phase-21/P21-02-mariadb-plan-and-transactions.md) | MariaDB: execution plan, transaction probe and the support matrix | P21-01 | done |
| [P21-03](phase-21/P21-03-oracle-bridge-protocol.md) | Oracle bridge: cancel, transactions, several result sets and DBMS_OUTPUT | none | done |
| [P21-04](phase-21/P21-04-oracle-schema-objects.md) | Data.Oracle: indexes, foreign keys, defaults, routines, triggers and view definitions | P21-03 | done |
| [P21-05](phase-21/P21-05-sql-oracle-dialect.md) | Sql: Oracle dialect (tokenizer, splitter, keywords, quoting, types, functions) | none | done |
| [P21-06](phase-21/P21-06-sql-oracle-ddl-generator.md) | Sql: Oracle DDL generator (CREATE, ALTER, DROP) for the table designer | P21-04, P21-05 | done |
| [P21-07](phase-21/P21-07-oracle-grid-editing.md) | Oracle: grid editing, generated keys and column types | P21-03, P21-05 | done |
| [P21-08](phase-21/P21-08-oracle-plan-terminal-tls.md) | Oracle: execution plan, sqlplus terminal and TCPS | P21-03 | done |
| [P21-09](phase-21/P21-09-oracle-verification-and-docs.md) | Oracle: end-to-end verification in both heads and the support matrix | P21-03 ... P21-08 | done |
| [P21-10](phase-21/P21-10-informix-driver-poc.md) | Informix: driver proof of concept under Native AOT (decision card) | none | done |
| [P21-11](phase-21/P21-11-informix-provider.md) | Data.Informix: own ODBC layer and provider (connect, execute, stream, schema reading) | P21-10 | split into P21-103 ... P21-106 |
| [P21-12](phase-21/P21-12-sql-informix-dialect.md) | Sql: Informix dialect (tokenizer, splitter, keywords, quoting, types, functions; the tokenizer exists since P21-106) | P21-106 | done |
| [P21-13](phase-21/P21-13-other-engines-feasibility.md) | Other engines: DB2, ClickHouse, Snowflake and BigQuery feasibility report | P21-10 | done |
| [P21-14](phase-21/P21-14-nosql-feasibility.md) | NoSQL: MongoDB and Redis feasibility report | none | done |
| [P21-15](phase-21/P21-15-adr-drivers-without-rebuild.md) | ADR: adding drivers without rebuilding, under Native AOT (feasibility) | P21-10 | done |
| [P21-16](phase-21/P21-16-tls-certificate-files.md) | Core and Data: TLS certificate files (CA, client certificate and key) | none | done |
| [P21-17](phase-21/P21-17-tls-certificate-files-ui.md) | Connection editor: TLS certificate file fields (Presentation, WinUI, Avalonia) | P21-16 | done |
| [P21-18](phase-21/P21-18-proxy-forwarder.md) | Core and Platform: SOCKS5 and HTTP CONNECT proxy for connections | none | done |
| [P21-19](phase-21/P21-19-proxy-ui.md) | Connection editor: proxy fields (Presentation, WinUI, Avalonia) | P21-18 | done |
| [P21-20](phase-21/P21-20-password-sources.md) | Platform and Presentation: password sources (stored, ask on connect, external command) | none | done |
| [P21-21](phase-21/P21-21-password-sources-ui.md) | Password sources in both heads (editor choice and the password prompt) | P21-20 | done |
| [P21-22](phase-21/P21-22-sql-symbol-resolver.md) | Sql: symbol resolution for go to definition and find usages | none | done |
| [P21-23](phase-21/P21-23-presentation-definition-and-usages.md) | Presentation: go to definition and find usages commands | P21-22 | done |
| [P21-24](phase-21/P21-24-winui-definition-and-usages.md) | WinUI: F12, Ctrl+click and usage highlights in the LoomEditor | P21-23 | done |
| [P21-25](phase-21/P21-25-avalonia-definition-and-usages.md) | Avalonia: F12, Ctrl+click and usage highlights | P21-23, P21-24 | done |
| [P21-26](phase-21/P21-26-sql-rename-plan.md) | Sql: rename plan for a table or a column in a script text | P21-22 | done |
| [P21-27](phase-21/P21-27-presentation-rename-refactoring.md) | Presentation: rename refactoring across open editors and snippets, with the DDL | P21-26 | done |
| [P21-28](phase-21/P21-28-heads-rename-preview.md) | WinUI and Avalonia: the rename dialog with its preview | P21-27 | done |
| [P21-29](phase-21/P21-29-template-variables.md) | Query parameters: `${name}` text variables and values kept across tabs | none | done |
| [P21-30](phase-21/P21-30-presentation-script-run-report.md) | Presentation: script run report, error position and stop / continue policy | none | done |
| [P21-31](phase-21/P21-31-winui-script-run-report.md) | WinUI: the script report result and the error policy menu | P21-30 | done |
| [P21-32](phase-21/P21-32-avalonia-script-run-report.md) | Avalonia: the script report result and the error policy menu | P21-30, P21-31 | done |
| [P21-33](phase-21/P21-33-script-files.md) | Platform and Presentation: open and save .sql script files, tabs bound to files, recent files | none | done |
| [P21-34](phase-21/P21-34-presentation-files-panel-bookmarks.md) | Presentation: Files panel (script folders, favorites) and line bookmarks | P21-33, P21-27 | done |
| [P21-35](phase-21/P21-35-winui-files-panel.md) | WinUI: the Files panel and bookmark gutter marks | P21-34 | done |
| [P21-36](phase-21/P21-36-avalonia-files-panel.md) | Avalonia: the Files panel and bookmark gutter marks | P21-34, P21-35 | done |
| [P21-37](phase-21/P21-37-git-status-diff-commit.md) | Platform and Presentation: small, optional Git support for script folders | P21-34 | done |
| [P21-38](phase-21/P21-38-heads-git.md) | WinUI and Avalonia: Git status marks, diff tab and commit dialog | P21-37, P21-35, P21-36 | done |
| [P21-39](phase-21/P21-39-presentation-copy-as-and-script-as.md) | Presentation: copy rows as INSERT / UPDATE / DELETE / CSV / JSON / Markdown, and script a table as SELECT / INSERT / UPDATE / DELETE | none | done |
| [P21-40](phase-21/P21-40-heads-copy-as-menus.md) | WinUI and Avalonia: Copy as submenu in the grid and Script as items in the explorer | P21-39 | done |
| [P21-41](phase-21/P21-41-presentation-foreign-key-navigation.md) | Presentation: follow a foreign key from a grid cell, and back to the referencing rows | none | done |
| [P21-42](phase-21/P21-42-heads-foreign-key-navigation.md) | WinUI and Avalonia: foreign key navigation from the grid | P21-41, P21-40 | done |
| [P21-43](phase-21/P21-43-core-data-comparer.md) | Core: row comparer for data compare (merge by primary key) | none | done |
| [P21-44](phase-21/P21-44-sql-data-sync-script.md) | Sql: data sync script from the row differences | P21-43 | done |
| [P21-45](phase-21/P21-45-presentation-data-compare-tab.md) | Presentation: the data compare tab | P21-43, P21-44 | done |
| [P21-46](phase-21/P21-46-winui-data-compare-view.md) | WinUI: the data compare view | P21-45 | done |
| [P21-47](phase-21/P21-47-avalonia-data-compare-view.md) | Avalonia: the data compare view | P21-45, P21-46 | done |
| [P21-48](phase-21/P21-48-presentation-ddl-export-and-sql-dump.md) | Presentation: export a schema's DDL and dump data as generated SQL | P21-44 | done |
| [P21-49](phase-21/P21-49-platform-native-dump-restore.md) | Platform and Presentation: backup and restore with the engine's own tools, and restore of a SQL file | P21-48, P21-30 | done |
| [P21-50](phase-21/P21-50-heads-dump-restore-dialog.md) | WinUI and Avalonia: export DDL, dump and restore dialogs | P21-48, P21-49 | done |
| [P21-51](phase-21/P21-51-presentation-json-tree.md) | Presentation: JSON value as a collapsible, searchable tree | none | done |
| [P21-52](phase-21/P21-52-winui-json-tree.md) | WinUI: the JSON tree in the preview pane | P21-51 | done |
| [P21-53](phase-21/P21-53-avalonia-json-tree.md) | Avalonia: the JSON tree in the preview pane | P21-51, P21-52 | done |
| [P21-54](phase-21/P21-54-presentation-binary-hex-image.md) | Presentation: binary values as a hex dump or an image | none | done |
| [P21-55](phase-21/P21-55-winui-hex-image-viewer.md) | WinUI: hex and image viewer in the preview pane | P21-54 | done |
| [P21-56](phase-21/P21-56-avalonia-hex-image-viewer.md) | Avalonia: hex and image viewer in the preview pane | P21-54, P21-55 | done |
| [P21-57](phase-21/P21-57-presentation-geometry-model.md) | Presentation: geometry and GeoJSON model for a map-like preview | P21-51 | done |
| [P21-58](phase-21/P21-58-winui-geometry-viewer.md) | WinUI: geometry viewer on a Win2D canvas | P21-57 | done |
| [P21-59](phase-21/P21-59-avalonia-geometry-viewer.md) | Avalonia: geometry viewer canvas | P21-57, P21-58 | done |
| [P21-60](phase-21/P21-60-presentation-chart-model.md) | Presentation: chart model from a result set | none | done |
| [P21-61](phase-21/P21-61-winui-chart-view.md) | WinUI: chart view of a result | P21-60 | done |
| [P21-62](phase-21/P21-62-avalonia-chart-view.md) | Avalonia: chart view of a result | P21-60, P21-61 | done |
| [P21-63](phase-21/P21-63-presentation-column-statistics.md) | Presentation: column statistics (count, nulls, distinct, min, max, mean, histogram) | none | done |
| [P21-64](phase-21/P21-64-heads-column-statistics.md) | WinUI and Avalonia: column statistics in the column menu | P21-63 | done |
| [P21-65](phase-21/P21-65-presentation-test-data-generator.md) | Presentation: test data generator for a table | none | done |
| [P21-66](phase-21/P21-66-heads-test-data-generator.md) | WinUI and Avalonia: the test data generator dialog | P21-65 | done |
| [P21-67](phase-21/P21-67-core-cross-engine-type-mapping.md) | Core: neutral column type model and the SQLite to PostgreSQL mapping | none | done |
| [P21-68](phase-21/P21-68-core-cross-engine-comparer.md) | Core: cross-engine comparer ("equivalent under mapping") | P21-67 | done |
| [P21-69](phase-21/P21-69-sql-cross-engine-migration-script.md) | Sql: PostgreSQL migration script from a SQLite comparison | P21-68 | done |
| [P21-70](phase-21/P21-70-presentation-cross-engine-compare.md) | Presentation: cross-engine mode of the schema compare tab (pair picker, mapping review) | P21-69 | done |
| [P21-71](phase-21/P21-71-winui-cross-engine-compare.md) | WinUI: mapping review step and equivalent rows in the schema compare view | P21-70 | done |
| [P21-72](phase-21/P21-72-avalonia-cross-engine-compare.md) | Avalonia: mapping review step and equivalent rows in the schema compare view | P21-70, P21-71 | done |
| [P21-73](phase-21/P21-73-sql-role-user-ddl.md) | Sql: create, alter and drop users and roles, and role membership, per dialect | none | done |
| [P21-74](phase-21/P21-74-data-security-readers-mysql-sqlserver.md) | Data: security readers for MySQL and SQL Server (roles, users, memberships) | P21-73 | done |
| [P21-75](phase-21/P21-75-presentation-role-management.md) | Presentation: user and role management in the security tab | P21-73, P21-74 | done |
| [P21-76](phase-21/P21-76-winui-role-management.md) | WinUI: user and role editor in the security view | P21-75 | done |
| [P21-77](phase-21/P21-77-avalonia-role-management.md) | Avalonia: user and role editor in the security view | P21-75, P21-76 | done |
| [P21-78](phase-21/P21-78-presentation-keymap.md) | Platform and Presentation: configurable keyboard shortcuts (keymap) | none | done |
| [P21-79](phase-21/P21-79-winui-keymap.md) | WinUI: keys through the keymap and the Keymap settings page | P21-78 | done |
| [P21-80](phase-21/P21-80-avalonia-keymap.md) | Avalonia: keys through the keymap and the Keymap settings page | P21-78, P21-79 | done |
| [P21-81](phase-21/P21-81-custom-themes-model.md) | Design system, Platform and Presentation: custom themes (token overrides) | none | done |
| [P21-82](phase-21/P21-82-winui-custom-themes.md) | WinUI: apply custom themes at runtime | P21-81 | done |
| [P21-83](phase-21/P21-83-avalonia-custom-themes.md) | Avalonia: apply custom themes at runtime | P21-81, P21-82 | done |
| [P21-84](phase-21/P21-84-winui-collapsible-properties-panel.md) | Presentation and WinUI: collapsible right properties panel with an icon rail | none | done |
| [P21-85](phase-21/P21-85-avalonia-collapsible-properties-panel.md) | Avalonia: collapsible right properties panel with an icon rail | P21-84 | done |
| [P21-123](phase-21/P21-123-winui-parameters-panel-crash.md) | WinUI crash when the parameters panel opens, then typed panel values | P21-29, P21-121 | done |
| [P21-124](phase-21/P21-124-mysql-dump-unqualified-names.md) | MySQL / MariaDB: a schema dump restores into the connected database | P21-48, P21-49 | done |
| [P21-86](phase-21/P21-86-linux-build-publish-first-run.md) | Linux: first build, Native AOT publish and start of the Avalonia head | none | todo |
| [P21-87](phase-21/P21-87-linux-avalonia-drive.md) | Linux: verification pass of the Avalonia head | P21-86 | todo |
| [P21-88](phase-21/P21-88-macos-build-publish-first-run.md) | macOS: first build, Native AOT publish and start of the Avalonia head | P21-86 | todo |
| [P21-89](phase-21/P21-89-linux-macos-packaging-run.md) | Linux and macOS: run the packaging and the update flow once | P21-86, P21-88 | todo |
| [P21-90](phase-21/P21-90-local-script-history.md) | Local history of script files and query tabs (undo across sessions) | P21-33 | done |
| [P21-91](phase-21/P21-91-issue-tracker-link.md) | Help menu: report an issue (link to the issue tracker) | none | done |
| [P21-92](phase-21/P21-92-ai-provider-contract.md) | AI assistant (1/5): provider contract, settings and key storage | none (last, owner request) | done |
| [P21-93](phase-21/P21-93-ai-context-and-privacy.md) | AI assistant (2/5): schema context, privacy filter and the payload preview | P21-92 | done |
| [P21-94](phase-21/P21-94-presentation-ai-assistant.md) | AI assistant (3/5): Presentation (generate SQL, explain, fix an error) | P21-93, P21-30 | done |
| [P21-95](phase-21/P21-95-winui-ai-assistant.md) | AI assistant (4/5): WinUI panel and settings | P21-94 | done |
| [P21-96](phase-21/P21-96-avalonia-ai-assistant.md) | AI assistant (5/5): Avalonia panel and settings, README and privacy notes | P21-94, P21-95 | done |
| [P21-97](phase-21/P21-97-mariadb-activity-statement-text.md) | MariaDB: blocked statement text in the activity reader | P21-01 | done |
| [P21-98](phase-21/P21-98-mariadb-corpus-and-tls-tests.md) | MariaDB: SQL corpus JSON operators and the TLS test premise | P21-01 | done |
| [P21-99](phase-21/P21-99-oracle-wallet-editor-field.md) | Oracle: wallet folder in the connection editors | P21-08 | done |
| [P21-100](phase-21/P21-100-oracle-session-after-killed-bridge.md) | Oracle: a killed bridge leaves the session looking connected | P21-03 | done |
| [P21-101](phase-21/P21-101-oracle-missing-password-message.md) | Oracle: an empty password gives "Value cannot be null" | P21-03 | done |
| [P21-102](phase-21/P21-102-presentation-tests-hang.md) | Presentation tests hang intermittently (SchemaCompareViewModelTests) | none | done |
| [P21-103](phase-21/P21-103-informix-odbc-layer.md) | Data.Informix: own ODBC layer (handles, connect, execute, text fetch, diagnostics) | P21-10 | done |
| [P21-104](phase-21/P21-104-informix-odbc-values-cancel-transactions.md) | Data.Informix: typed values, parameters, cancel, transactions and the database connection | P21-103 | done |
| [P21-105](phase-21/P21-105-informix-schema-reading.md) | Data.Informix: schema reading (tables, columns, keys, indexes, routines, triggers, views) | P21-104 | done |
| [P21-106](phase-21/P21-106-informix-provider-registration.md) | Informix: DatabaseDialect, provider registration, connection editor tile, clidriver packaging, AOT check and docs | P21-105 | done |
| [P21-110](phase-21/P21-110-installer-ibm-eula-screen.md) | Installer: a real EULA screen for the IBM clidriver licence | P21-106 | done |
| [P21-111](phase-21/P21-111-informix-clidriver-linux-macos.md) | Informix: clidriver for Linux and macOS | P21-106 | todo |
| [P21-112](phase-21/P21-112-editable-source-reasons-uitext.md) | Editor: localise the read-only reasons of EditableSourceAnalyzer | P21-12 | done |
| [P21-113](phase-21/P21-113-avalonia-tests-hang.md) | Avalonia tests hang intermittently (DesignerUiTests) | none | done |
| [P21-114](phase-21/P21-114-workspace-timer-ticks-off-the-ui-thread.md) | Avalonia tests: workspace timer ticks ran off the UI thread | none | done |
| [P21-115](phase-21/P21-115-result-header-layout-model.md) | Presentation: result header collapse rule, row count and pending texts | P21-112 | done |
| [P21-116](phase-21/P21-116-winui-result-header.md) | WinUI: two-row result header that collapses without wrapping | P21-115 | done |
| [P21-117](phase-21/P21-117-avalonia-result-header.md) | Avalonia: two-row result header that collapses without wrapping | P21-115, P21-116 | done |
| [P21-118](phase-21/P21-118-presentation-foreign-key-cell-button.md) | Presentation: which grid cells get a foreign key button, and what it opens | P21-41 | done |
| [P21-119](phase-21/P21-119-winui-foreign-key-cell-button.md) | WinUI: a foreign key button inside the grid cell | P21-118 | done |
| [P21-121](phase-21/P21-121-typed-foreign-key-follow-values.md) | Typed values for follow-a-foreign-key navigation (`integer = text` on PostgreSQL) | P21-41 | done |
| [P21-122](phase-21/P21-122-editor-input-after-following-a-key.md) | Query tab editor stops accepting typed text after following a foreign key and coming back (investigation) | P21-119, P21-121 | done |
| [P21-120](phase-21/P21-120-avalonia-foreign-key-cell-button.md) | Avalonia: a foreign key button inside the grid cell | P21-118, P21-119 | done |
| [P22-01](phase-22/P22-01-dpapi-delete-missing-folder.md) | Platform: deleting a secret when the secrets folder does not exist | none | done |
| [P22-02](phase-22/P22-02-winui-connection-dialog-heap-crash.md) | WinUI: native crash after reopening the connection editor (investigation) | P22-01 | done |
| [P22-03](phase-22/P22-03-mysql-dump-view-bodies.md) | MySQL / MariaDB dump: unqualified names inside view bodies | P21-124 | done |
| [P22-04](phase-22/P22-04-query-toolbar-ai-button-overlap.md) | Query toolbar: the AI button no longer covers the transaction mode buttons | none | done |
| [P22-21](phase-22/P22-21-drive-window-picker-and-modifier-click.md) | Tooling: file picker windows and modifier clicks in Drive-Window.ps1 | none | done |
| [P22-05](phase-22/P22-05-presentation-assistant-sample-rows.md) | AI assistant: the per-request sample rows choice (Presentation) | P21-94 | done |
| [P22-06](phase-22/P22-06-winui-assistant-sample-rows-and-fix-diff.md) | AI assistant: sample rows tick and fix diff rows (WinUI) | P22-05 | done |
| [P22-07](phase-22/P22-07-avalonia-assistant-sample-rows-and-fix-diff.md) | AI assistant: sample rows tick and fix diff rows (Avalonia), docs | P22-05, P22-06 | done |
| [P22-08](phase-22/P22-08-platform-dbeaver-profile-reader.md) | Platform: read DBeaver connection profiles (.dbp, data-sources.json) | none | done |
| [P22-09](phase-22/P22-09-presentation-dbeaver-import.md) | Presentation: the DBeaver import flow | P22-08 | done |
| [P22-10](phase-22/P22-10-winui-dbeaver-import.md) | WinUI: import connections from DBeaver | P22-09, P22-21 | done |
| [P22-11](phase-22/P22-11-avalonia-dbeaver-import.md) | Avalonia: import connections from DBeaver, docs | P22-09, P22-10 | done |
| [P22-12](phase-22/P22-12-core-mysql-type-mapper-and-pairs.md) | Core: MySQL type mapper and a pair table for the cross-engine compare | P21-72 | done |
| [P22-13](phase-22/P22-13-sql-mysql-to-postgres-migration-script.md) | Sql: PostgreSQL migration script from a MySQL comparison | P22-12 | done |
| [P22-14](phase-22/P22-14-presentation-mysql-to-postgres-compare.md) | Presentation: offer the MySQL to PostgreSQL pair in schema compare, proof and docs | P22-13 | done |
| [P22-15](phase-22/P22-15-clickhouse-connection.md) | Data.ClickHouse: connection, execute and stream (read-mostly) | P21-13 | done |
| [P22-16](phase-22/P22-16-clickhouse-schema-reading.md) | Data.ClickHouse: schema reading | P22-15 | done |
| [P22-17a](phase-22/P22-17a-clickhouse-dialect-and-registration.md) | ClickHouse: dialect, provider registration and the read-only answers | P22-16 | done |
| [P22-17b](phase-22/P22-17b-presentation-clickhouse-write-gates.md) | Presentation: refuse every write path on ClickHouse before any statement | P22-17a | done |
| [P22-17c](phase-22/P22-17c-clickhouse-query-flow-and-parity.md) | ClickHouse: query-tab flow against a container, the affected-row count and the engine parity note | P22-17b, P22-18 | done |
| [P22-18](phase-22/P22-18-sql-clickhouse-dialect.md) | Sql: ClickHouse dialect (tokenizer, splitter, keywords, quoting, types, functions, grammar) | P22-17a | done |
| [P22-19](phase-22/P22-19-heads-clickhouse-tile-and-docs.md) | ClickHouse in both heads: editor tile, icon, drive and docs | P22-17b, P22-17c, P22-18 | done |
| [P22-20](phase-22/P22-20-db2-odbc-probe.md) | DB2 LUW: proof of concept on the own ODBC layer (decision card) | P21-104 | todo |
| [P22-22](phase-22/P22-22-winui-multi-delete-and-import-drive.md) | WinUI: drive the multi-delete checklist and the import wizard past step 1 | P22-21 | partial |
| [P22-26](phase-22/P22-26-winui-native-crash-explorer-filter.md) | WinUI: intermittent native crash in the explorer with a filter active | P22-22 | todo |
| [P22-23](phase-22/P22-23-avalonia-multi-delete-drive.md) | Avalonia: drive the multi-delete checklist | P22-21, P22-22 | partial |
| [P22-27](phase-22/P22-27-schema-refresh-fails-after-drop-under-view.md) | Dropping a table that a view reads: schema refresh fails, explorer stale | P22-23 | done |
| [P22-28](phase-22/P22-28-status-bar-connection-and-stale-properties.md) | Status bar shows another connection name; Properties keeps a dropped table | P22-23 | partial |
| [P22-24](phase-22/P22-24-sql-clickhouse-parser-constructs.md) | Sql: ClickHouse constructs the parser rejects (FINAL, PREWHERE, ARRAY JOIN, SETTINGS, array literals) | P22-18 | done |
| [P22-25](phase-22/P22-25-clickhouse-driver-format-json.md) | ClickHouse driver: SELECT ... FORMAT JSON fails at run time | P22-24 | done |
| [P23-01](phase-23/P23-01-presentation-assistant-yaapic-design.md) | Presentation: assistant state for the Yaapic-style panel, preview and settings | P22-07 | done |
| [P23-02](phase-23/P23-02-winui-assistant-docked-panel.md) | WinUI: the assistant as a right-docked panel (Yaapic layout) | P23-01 | done |
| [P23-03](phase-23/P23-03-winui-assistant-preview-review-settings.md) | WinUI: Yaapic-style preview, fix review dialog and the turn-on flow in settings | P23-02 | done |
| [P23-04](phase-23/P23-04-avalonia-assistant-docked-panel.md) | Avalonia: the assistant as a right-docked panel (Yaapic layout) | P23-01, P23-02 | done |
| [P23-05](phase-23/P23-05-avalonia-assistant-preview-review-settings.md) | Avalonia: Yaapic-style preview, fix review and turn-on flow; docs | P23-03, P23-04 | partial |
| [P24-01](phase-24/P24-01-winui-settings-nav-icons.md) | WinUI: a distinct icon for each Settings section | none | done |
| [P24-02](phase-24/P24-02-avalonia-settings-nav-icons.md) | Avalonia: a distinct icon for each Settings section | P24-01 | done |
| [P24-03](phase-24/P24-03-platform-bounded-process-runner.md) | Platform: one bounded process runner shared by the password command and the CLI assistant | none | done |
| [P24-04](phase-24/P24-04-platform-cli-assistant-provider.md) | Platform: an assistant provider that runs a locally installed AI CLI | P24-03, P23-01 | done |
| [P24-05](phase-24/P24-05-presentation-cli-settings-and-consent.md) | Presentation: CLI presets, detection, turn-on rules and consent | P24-04 | done |
| [P24-06](phase-24/P24-06-presentation-cli-panel-and-preview.md) | Presentation: CLI readiness, errors in the panel and the command in the preview | P24-05 | done |
| [P24-07](phase-24/P24-07-winui-cli-assistant.md) | WinUI: choose an AI CLI in Settings and use it from the assistant panel | P24-06, P23-03 | done |
| [P24-08](phase-24/P24-08-avalonia-cli-assistant-and-docs.md) | Avalonia: the AI CLI in Settings and the panel; README, changelog and ADR 0020 | P24-07, P23-05 | done |
| [P24-09](phase-24/P24-09-presentation-preview-text-language.md) | Presentation: which preview text is shown highlighted, and the wrap switch | none | done |
| [P24-10](phase-24/P24-10-winui-json-text-loomeditor.md) | WinUI: the JSON text of the preview pane in LoomEditor | P24-09 | done |
| [P24-11](phase-24/P24-11-avalonia-json-text-loomeditor-and-docs.md) | Avalonia: the JSON text of the preview pane in LoomEditor; README and changelog | P24-10 | done |
| [P25-01](phase-25/P25-01-data-server-version-never-throws.md) | Data: the server version is read once at open and never throws | none | todo |
| [P25-02](phase-25/P25-02-shared-crash-log-and-error-reporter.md) | Shared crash log and an unexpected-error reporter for both heads | none | todo |
| [P25-03](phase-25/P25-03-winui-last-resort-handler.md) | WinUI: an exception nobody caught is logged and shown, the app keeps running | P25-02 | todo |
| [P25-04](phase-25/P25-04-avalonia-last-resort-handler.md) | Avalonia: an exception nobody caught is logged and shown, the app keeps running | P25-03 | todo |
| [P25-05](phase-25/P25-05-data-connection-health-contract.md) | Data: a connection-health contract, with PostgreSQL, SQLite and ClickHouse | P25-01 | todo |
| [P25-06](phase-25/P25-06-data-connection-health-other-engines.md) | Data: connection health for MySQL / MariaDB, SQL Server, Oracle and Informix | P25-05 | todo |
| [P25-07](phase-25/P25-07-presentation-no-escaping-db-exceptions.md) | Presentation: no database exception escapes a command or a fire-and-forget call | P25-02 | todo |
| [P25-08](phase-25/P25-08-presentation-session-connection-state.md) | Presentation: a session knows its connection was lost (transaction, edits, timers) | P25-05, P25-06, P25-07 | todo |
| [P25-09](phase-25/P25-09-presentation-reconnect.md) | Presentation: Reconnect a lost session in place, tunnel and secrets included | P25-08 | todo |
| [P25-10](phase-25/P25-10-presentation-idle-check-and-read-retry.md) | Presentation: idle check before use, automatic reconnect, retry reads once, never writes | P25-09 | todo |
| [P25-11](phase-25/P25-11-data-platform-keep-alive.md) | Data and Platform: keep-alive on database connections and tunnels | P25-01 | todo |
| [P25-12](phase-25/P25-12-presentation-connection-state-for-views.md) | Presentation: what the views show for a lost session, and the resilience settings | P25-10, P25-11 | todo |
| [P25-13](phase-25/P25-13-winui-connection-lost-ui.md) | WinUI: connection-lost banner, Reconnect, explorer and status bar state, settings | P25-12, P25-03 | todo |
| [P25-14](phase-25/P25-14-avalonia-connection-lost-ui-and-docs.md) | Avalonia: connection-lost banner, Reconnect, state, settings; README and changelog | P25-13, P25-04 | todo |
| [P25-15](phase-25/P25-15-verification-lost-connection-matrix.md) | Verification: the lost-connection matrix as container tests and head drives | P25-14 | todo |

### Phase 9 - Visual conformance

Goal: make both heads look like the owner's high-fidelity mockups (`docs/design/mockups/`, numbers and decisions in `docs/design/visual-spec.md`). Phase 9 changes appearance and layout, not features: mockup elements without a feature behind them are listed in `visual-spec.md` section 10 and are not drawn.

- Branch: implement phase 9 on a new branch `phase-9-visual-conformance`, cut from `main` **after phase 8 is merged** (P9-15 and P9-16 edit files of P8-16/P8-17). Do not start it from `phase-8-data-grid-editing`.
- Order: P9-01 ... P9-04 are foundations and tools (any order, P9-01 and P9-02 first), then styles (P9-05/06), then each head screen by screen. Avalonia and WinUI cards of the same screen are independent of each other.
- Cards that need a screenshot use the tools of P9-02 and the procedure of `visual-spec.md` section 11; a card whose screen cannot be driven must say what the owner has to check by hand.

### Phase 10 - Localization fr/en

Goal: the whole application is bilingual French / English in both heads. Decisions (final, details in the cards and in ADR 0007 written by P10-18): two catalogs with identical keys (`UiTextCatalogFr`, `UiTextCatalogEn`), plurals through `FormatPlural`, setting `System default / Francais / English` (System = French when the OS UI language is French, otherwise English), the language applies after a restart, numbers and dates follow the language, database / driver messages, SQL and user data are never translated, completeness is enforced by tests (catalog parity, used keys, scanner over code and XAML).

- Branch: implement phase 10 on the existing branch `phase-10-localization` (cut from the unmerged `fix-winui-connection-file-picker`, commit `e85c84b`); do not create another branch.
- Order: P10-01 ... P10-04 are the foundation (P10-03 is independent and can come second), then the head settings cards P10-05/06, the helper cards P10-07 ... P10-09, then the migration cards P10-10 ... P10-16 (each covers BOTH heads and the Presentation strings of one area; shared procedure in [migration-recipe.md](phase-10/migration-recipe.md); work list in `phase-10/inventory.md`, generated by P10-03), then P10-17 (guards) and P10-18 (docs).
- Cards that change what is on screen are checked by capturing both heads with `SQUILL_LANGUAGE=en` and `fr` (tools of P9-02); a screen that cannot be driven is listed in the card's report as "to check by hand".

### Phase 11 - Engine parity

Goal: every feature works fully and is **verified against a real server** on the four base engines (SQLite, PostgreSQL, MySQL, SQL Server); no new engine. Starting point (audit of 2026-11-03): the Testcontainers tests gated by `SQUILL_DOCKER_TESTS=1` never ran (no Docker; Podman 5.6.2 is installed); the profile has no TLS or timeout options and SQL Server trusts the certificate only for the literal host `localhost`; the drivers read the first result set only and drop server messages; the schema model has tables and views only (no routines, triggers, view definitions, materialized views) and the explorer lists the profile's database only; only a handful of column types were ever read or edited; the parser, completion and DDL generators were tested on crafted samples, never against statements a server accepts; the grid edit flow, several popups, the SSH tunnel and the terminal launch were never driven end to end; Avalonia still uses AvaloniaEdit (ADR 0002).

- Branch: implement phase 11 on the existing branch `phase-11-engine-parity`; do not create another branch.
- Order: P11-01 ... P11-05 first (containers and CI, so everything after can be tested for real), then the gaps by value: connection options P11-06 ... P11-09, cancel and timeout P11-10, result sets P11-11 ... P11-14, schema objects P11-15 ... P11-22, databases P11-23/24, then the per-feature verification cards P11-25 ... P11-35 (types, SQL corpus, designer, ER, export, grid edit, terminal, SSH), then one end-to-end card per engine P11-36 ... P11-39 (WinUI driven first, Avalonia smoke), last P11-40 (docs and support matrix). WinUI cards come before their Avalonia twins.
- Shared procedures (containers, verification report format, sample schemas): [verification-recipe.md](phase-11/verification-recipe.md).
- Cards that need a container use `rtk pwsh eng/run-docker-tests.ps1` (P11-01); a card must stop and report when Podman is unavailable and never mark Docker-gated tests as verified when they were skipped. Bugs found by verification cards that are too big for the card get a new card `P11-41` onwards (added to this index).

### Phase 12 - Release, installer and automatic updates

Goal: a user installs SQuilL with one `Setup.exe`, is told when a newer version exists, updates in two clicks without losing data, and a maintainer cuts a release by pushing a tag. Decisions (final, details in [release-recipe.md](phase-12/release-recipe.md) and in ADR 0009 written by P12-20): Velopack (installer, delta packages, feed on GitHub Releases of `squillapp/squill`), Windows WinUI head first (x64; arm64 only if Native AOT allows, P12-18), Avalonia Linux/macOS packaging last and optional (P12-21), channels `stable` and `beta` (Velopack channel `<channel>-<arch>`), one version file `eng/Version.props` with tag `v<version>`, no network call until the user chose a check frequency (one-time question, default `NotAsked`), nothing applied without a click, user data in `%APPDATA%\SQuilL` never touched by install, update or uninstall.

- Branch: implement phase 12 on the existing branch `phase-12-release`; do not create another branch. Never push a `v*` tag from a card (it would publish a real Release).
- Order: P12-01 first (Velopack under Native AOT: if its stop rule triggers, the Platform/engine cards are rewritten before anything else), then versioning and build P12-02 ... P12-06, then update logic P12-07 ... P12-09 (Platform), P12-10 ... P12-12 (Presentation), the heads P12-13 / P12-14 (WinUI) before P12-15 (Avalonia), the CI release P12-16 / P12-17 / P12-18, then verification P12-19 and docs P12-20, optional P12-21 last.
- Status: P12-01 to P12-20 are done. P12-19 is done for its automated part (install, update, uninstall, data kept: all green); its by-hand checklist in [docs/verification/release.md](../verification/release.md) is pending the owner. P12-21 (Avalonia Linux/macOS packaging) is done but was never run on a real Linux or macOS desktop. The first real release (tag `v0.1.0`) is the owner's decision after reading that report.
- Cards that package run in the background (an AOT publish takes minutes), never run an installer except P12-01 (throwaway id `SQuilLPoc`) and P12-19 (`SQuilLVerify`), and clean `artifacts/` afterwards. Bugs found by P12-19 too big for the card get `P12-22` onwards (added to this index).

### Phase 13 - Execution plan (mockup M06) - done except the owner's manual checklist ([verification/plan.md](../verification/plan.md))

Goal: `Expliquer` and `Analyser` on the query toolbar open a plan tab (`<name> · Plan`) with the tree / graph / text views, relative cost, estimated and actual rows, warnings and, on SQL Server, the engine's missing-index suggestion, on SQLite, PostgreSQL, MySQL and SQL Server in both heads. Decisions (final, details in [plan-recipe.md](phase-13/plan-recipe.md) and in ADR 0010 written by P13-22): `Expliquer` never executes the statement; `Analyser` executes read-only statements only, in a rolled-back transaction where the engine allows it (PostgreSQL `BEGIN READ ONLY`, SQL Server transaction; MySQL has no wrapper); SQLite gives a structure only (no cost, estimate or timing, nothing invented); a figure the engine does not give is omitted; `Comparer...`, live statistics, app-invented index suggestions for PostgreSQL/MySQL, plan export, MariaDB and Oracle are out of scope; `Analyser` on a Production-environment connection asks for confirmation.

- Branch: implement phase 13 on the existing branch `phase-13-execution-plan`; do not create another branch.
- Order: model and analysis P13-01 ... P13-04, then providers P13-05 ... P13-10 (SQLite first, no container; PostgreSQL, MySQL, SQL Server need Podman, see [verification-recipe.md](phase-11/verification-recipe.md)), the shared engine scenario P13-11, Presentation P13-12 ... P13-14, WinUI P13-15 ... P13-17 before Avalonia P13-18 ... P13-20, verification P13-21, docs P13-22.
- Riskiest cards: P13-08 (MySQL `EXPLAIN ANALYZE` is parsed from indented text; stop rule in the card) and P13-09 / P13-10 (SQL Server showplan is connection state: a connection must never stay in showplan mode). Bugs found by P13-21 too big for the card get `P13-23` onwards (added to this index).

### Phase 14 - SQL completion: join conditions and a better popup - done except the owner's manual checklist ([verification/completion.md](../verification/completion.md))

Goal: picking a table after `JOIN` in the completion popup also writes the alias and the `ON a.x = b.y` condition from the foreign keys, and the popup in general proposes better: qualified names where the bare name would fail, columns ranked by keys, join keywords the engine accepts, functions, documentation text, the keyword-case setting, statement snippets. Decisions (final, details in [completion-recipe.md](phase-14/completion-recipe.md) and in ADR 0011 written by P14-19): join rows are added **above** the unchanged table list (one row per foreign key relation, both directions, composite keys, several keys between the same pair, self joins, same-name key fallback); the condition is written **existing table first, new table second for every join kind** (the `=` is symmetric, the join keyword decides which rows are kept) and only `INNER`, `LEFT`, `RIGHT`, `FULL` and plain `JOIN` get an `ON` (`CROSS`, `NATURAL`, comma, `APPLY` and a join that already has `ON` / `USING` do not); an alias is generated only when needed (another source has one, repeat of a table, self reference); everything is quoted per dialect; one undo step; all logic stays in `Squill.Sql/Completion`, the heads only map fields.

- Branch: implement phase 14 on the branch `phase-14-completion`; do not create another branch.
- Order: foundations P14-01 / P14-02 (item fields and head mapping), P14-03 (qualified tables), then the join pipeline P14-04 ... P14-09 (context, relations, alias, text, rows, ON clause), then P14-10 (auto-open after a space), P14-11 ... P14-16 (columns, ranking, keywords, functions and keyword case, documentation, snippets; each independent after its dependencies), the engine proof P14-17 (Podman, see [verification-recipe.md](phase-11/verification-recipe.md)), verification P14-18, docs P14-19. WinUI and Avalonia share the provider code, so there are no per-head cards beyond the field mapping.
- Riskiest cards: P14-08 (largest; performance guard on 5,000 tables) and P14-10 (a trigger character on space must not accept items nor slow typing). Bugs found by P14-17 / P14-18 too big for the card get `P14-20` onwards (added to this index).

### Phase 15 - Transactions and production confirmation (mockups M03, M04, M15) - done except the owner's manual checklist ([verification/transactions.md](../verification/transactions.md), [ADR 0012](../adr/0012-transactions-and-production-confirmation.md))

Goal: a query tab can run in manual-transaction mode with explicit `Valider` / `Annuler`, a visible "transaction open" state with the pending statement count, and a guard on every way out (close, disconnect, quit); on a Production connection every modifying statement, commit, grid commit and designer apply asks the M15 confirmation (statement, connection / database, planner estimate when cheap, typed database name for destructive statements). Decisions (final, details in [transactions-recipe.md](phase-15/transactions-recipe.md) and in ADR 0012 written by P15-20): the transaction belongs to the **session** (the connection is shared by every tab, so the toggle and buttons mirror it; per-tab connections are rejected for now); auto-commit is the default everywhere; in manual mode `BEGIN` is issued lazily before the first statement that is not read-only; PostgreSQL gets a `Failed` state after any error; MySQL DDL implicit commits ask first and statements that cannot run in a transaction are refused; the grid commit and the designer use savepoints inside an open transaction (they used to send `BEGIN`, which breaks a user transaction on every engine); a connection probe resynchronises the app's state with the server; typed confirmation only for `DELETE` / `UPDATE` without `WHERE`, `TRUNCATE` and `DROP`; `Entrée` always cancels; `Analyser` keeps its plain confirmation. Not built (no feature behind it): isolation levels, per-profile default mode, `Staging` confirmation, idle timeouts, Oracle, MariaDB.

- Branch: implement phase 15 on the existing branch `phase-15-transactions`; do not create another branch.
- Order: vocabulary and pure logic P15-01 ... P15-03, the four providers P15-04 (SQLite, also writes the shared scenario) ... P15-07 (PostgreSQL, MySQL, SQL Server need Podman, see [verification-recipe.md](phase-11/verification-recipe.md)), Presentation P15-08 ... P15-14 (P15-11 is independent after P15-01), WinUI P15-15 / P15-16 before Avalonia P15-17 / P15-18, verification P15-19, docs P15-20.
- Riskiest cards: P15-09 (changes how the grid commit and the designer bracket their statements; behavior on every engine must be proven), P15-06 (the MySQL probe may have to be "unknown"; stop rule in the card), P15-11 (planner estimates differ per engine; child-node rule proven on containers), P15-16 / P15-18 (`Entrée` must never confirm; window closing with an async question, nothing exists today). Bugs found by P15-19 too big for the card get `P15-21` onwards (added to this index).

### Phase 16 - Debug and polish (after transactions) - P16-01 ... P16-08 done ([ADR 0013](../adr/0013-ssh-host-keys.md)); owner findings from P16-09 onwards

Goal: fix what phases 14 and 15 left behind and what the code itself marks as a known gap (`shortcut:` comments, documented known limits), before any new mockup feature (M05 grid filter, M13 palette, M01 home and M09 ... M12 stay out of scope). Sources: `docs/poc/editor.md` (diagnostics on the UI thread), the `shortcut:` comments of `Squill.Sql`, `Squill.Platform/Ssh` and the SQLite DDL generator, and the `Staging` mismatch between the changelog and ADR 0012. The owner's own findings from hand-testing the AOT builds are added as `P16-09` onwards (and to this index); the cards above are the ones the repository alone justifies.

- Branch: implement phase 16 on the branch `phase-16-polish`; do not create another branch.
- Order: P16-01 ... P16-04 are independent (any order); P16-05 needs P16-04; WinUI P16-06 before Avalonia P16-07; docs P16-08 last.
- Riskiest cards: P16-04 (SSH.NET raises the host key event synchronously on the connect thread and a refused key must surface as the right exception; Docker-gated proof) and P16-01 (a stale result must never overwrite newer markers). Bugs found by the owner's manual checklists too big for a card get `P16-09` onwards.

### Phase 17 - Grid filter (mockup M05) and command palette (mockup M13)

Goal: the result grid gets the M05 filter bar (typed filter chips, a search box, a column menu with sort and a value filter, header marks) and the window gets the M13 command palette (`Ctrl+K`: actions, objects of every open connection, query history, go to line). Decisions (final, details in [filter-palette-recipe.md](phase-17/filter-palette-recipe.md) and in ADR 0014 written by P17-18): the filter and the sort are client-side over the rows already loaded (a view layer, `FilteredGridDataSource`, no server round trip); the grid is read-only while a filter, search or sort is active and a filter cannot start while edits are pending; export stays the whole committed result; the palette is a window overlay with modes by prefix (`>` actions, `#` objects, `:` line, `!` history), fuzzy matching with highlighted letters, and a history entry is inserted into the editor, never executed. Not built (no feature behind it): freeze / hide / fit width, the row side panel, block size and infinite scroll, the cell sum, filtering rows that carry edits, export of the filtered rows, OR groups, the `@ Symboles` mode and `FICHIERS` section of M13.

- Status: P17-01 ... P17-19 done.
- Branch: implement phase 17 on the branch `phase-17-grid-filter-palette`; do not create another branch.
- Order: the two features are independent. Filter: P17-01 ... P17-05 (pure logic, view, view-models), WinUI P17-06 / P17-07 before Avalonia P17-08 / P17-09. Palette: P17-10 ... P17-14, WinUI P17-15 before Avalonia P17-16. Then verification P17-17 and docs P17-18. Either feature may be implemented first; do not interleave a head card before its Presentation cards.
- Riskiest cards: P17-03 (a stale rebuild must never replace a newer one, 100,000+ rows must not freeze the UI thread), P17-04 (row identity: editing must be refused in Presentation while a view is active), P17-12 (50,000 objects searched per keystroke, opening an object of a non-active connection), P17-15 / P17-16 (focus and keys: `Ctrl+K` from the editor and the grid, no key reaching the editor behind the overlay; stop rules in the cards). Bugs found by P17-17 too big for the card get `P17-19` onwards (added to this index).

### Phase 18 - The remaining mockups (M01, M09, M10, M11, M12) and polish

Goal: build the five mockups the app does not have (`visual-spec.md` section 10): the home page (M01), schema compare with a migration script (M09), the CSV import wizard (M10), PostgreSQL roles and privileges (M11), the sessions and locks monitor (M12); then close the verification left open by phase 17 and two recorded visual gaps. Decisions (final, details in [mockups-recipe.md](phase-18/mockups-recipe.md) and in ADR 0015 written by P18-32): compare is structure only and between two databases of the same dialect; the privileges screen is PostgreSQL only; import is CSV into an existing table; the monitor covers PostgreSQL, MySQL and SQL Server; every write (migration script, GRANT / REVOKE, import, kill) goes through the statement runner, the session transaction rules and the phase 15 production confirmation; monitoring polls only while its tab is active. Not built (no feature behind it): projects, importing other tools' connections, DuckDB, data compare, role creation, default privileges, database-to-database transfer, value maps, Oracle in the monitor and compare.

- Status: P18-01 ... P18-32 done; P18-33 done; P18-34 (Avalonia status bar thread) done.
- Branch: implement phase 18 on the branch `phase-18-remaining-mockups`; do not create another branch.
- Order: the four features are independent. Home: P18-01 ... P18-04 first (P18-02 provides the short environment keys and the recent store other cards may reuse). Compare: P18-05 ... P18-07 (any order), P18-08, WinUI P18-09 before Avalonia P18-10. Sessions: P18-11, P18-12, P18-13, WinUI P18-14 before Avalonia P18-15. Privileges: P18-16 ... P18-18, P18-19, P18-20, P18-21. Import: P18-22 ... P18-25, P18-26, P18-27. P18-28 ... P18-30 are independent at any time. Then P18-31 (verification) and P18-32 (docs). Do not start a head card before its Presentation card.
- Riskiest cards: P18-08 and P18-19 (a write path that must never bypass the production confirmation), P18-13 (polling must never pile up or run in an inactive tab; MySQL lock tables stop rule), P18-24 (batch limits per engine, savepoints inside a user transaction, rejected rows). Docker-gated engine proofs need Podman ([verification-recipe.md](phase-11/verification-recipe.md)). Bugs found by P18-31 too big for the card get `P18-33` onwards (added to this index).

### Phase 19 - Debug and polish (after the remaining mockups)

Goal: fix what phase 18 and earlier phases recorded as broken or silently limited, and look at every screen that was only tested headless or in one theme, before any new feature. The owner's own list of issues was not available: the work comes from the repository (`docs/verification/`, `visual-spec.md` section 12, `shortcut:` comments, card done notes). Decisions (final, details in [debug-polish-recipe.md](phase-19/debug-polish-recipe.md) and in ADR 0016 written by P19-16): fix cards start with a failing test; agent verification cards never tick the owner's checklist boxes (they write `agent: ok / bug / not driven` in the `Result` column); a difference one small edit fixes is fixed in the verification card, a bigger one becomes a card `P19-17` onwards; no feature is built.

- Status: merged with partial cards, completed by phase 20. P19-01 ... P19-12, P19-14, P19-16 ... P19-19 done; P19-13, P19-15 and P19-20 partial (finished by P20-10 ... P20-20); P19-09, P19-11, P19-12, P19-14 and P19-18 left screens and captures not driven (finished by P20-10, P20-14 ... P20-17, P20-20).
- Branch: implement phase 19 on the branch `phase-19-debug-polish`; do not create another branch.
- Order: P19-01 ... P19-08 are independent (P19-04 before P19-05; P19-07 and P19-08 before every verification card). Then WinUI before Avalonia: P19-09, P19-10, P19-12, P19-13, then P19-11 (after P19-09 and P19-10), P19-14 (after P19-12), P19-15 (after P19-13). Last P19-16 (docs).
- Riskiest cards: P19-01 (every completion insertion goes through the quoting method), P19-02 (the inventory may find no production producer: stop rule), P19-07 (`PrintWindow` may return black for WinUI; the covered-window check is the supported fix), P19-13 (largest matrix: record `not driven (time)` rather than stretch a claim). Docker-gated drives need Podman ([verification-recipe.md](phase-11/verification-recipe.md)). Bugs found by the verification cards too big for the card get `P19-17` onwards (added to this index).

### Phase 20 - Verification left open by phase 19, and multi-table delete

Goal: **finish the verification and the fixes that phase 19 left open** (phase 19 was merged with P19-13, P19-15 and P19-20 partial and many screens not driven), and add one small feature. Cards that close phase 19 work: P20-01 (the missing window driver behind P19-09, P19-11, P19-13, P19-14, P19-15), P20-02 and P20-15 (P19-20: lookups, test, capture, production dialog), P20-03, P20-14 and P20-17 (P19-10 and P19-18: PostgreSQL screens, widths never seen; P19-12 and P19-14 `Failed` variant and plan rows), P20-10 and P20-16 (P19-09 and P19-11: M09, M10), P20-11, P20-12, P20-13 (P19-13) and P20-18, P20-19 (P19-15), P20-20 (P19-14 and P19-19 recapture). In detail: look at what phase 19 could not (the windows were never clicked: M09, M10, M09 ... M12 on Avalonia, the dark / English grid filter and palette, the completion popup, the designer, the ER diagram, pointer states, the light theme over a dark system, the PostgreSQL screens), fix what the repository itself records as unproven (the P19-18 and P19-20 fixes never seen, P19-20 without a test, a completion popup left open), and build one small feature from `docs/ideas.md`: select several tables in the explorer and drop them in one action. Decisions (final, details in [verification-recipe.md](phase-20/verification-recipe.md) and in ADR 0017 written by P20-21): one reusable window driver (`tools/visual/Drive-Window.ps1`) instead of throw-away scripts; verification cards never tick the owner's boxes; the multi-table drop is tables only, of one connection, never `CASCADE`, ordered by foreign keys, refused when a table outside the selection references one, atomic where the engine allows it, and the single drop moves to the same flow (today it skips the production confirmation and the session transaction). The owner's checklists in `docs/verification/` stay the owner's; `docs/verification/multi-delete.md` is prepared by P20-21. Not built: dropping views, `CASCADE`, selection across connections, undo.

- Status: all cards implemented. P20-01, P20-02, P20-04 ... P20-09 and P20-21 done; P20-03 and P20-10 ... P20-20 partial (accepted outcome, see "Left open by phase 20" below); P20-22 done and P20-23 (bugs found by the passes) done. Owner request 2026-11-23, P20-24 ... P20-28 todo: a DataGrip-style explorer filter (popup opened from an `n of m` badge on connection, database and schema rows; chooses the databases, schemas and tables shown, with wildcard patterns; saved per connection in the existing `table-filters` files, old files still read) that replaces the "Tables to show" dialog. Order: P20-24, P20-25, P20-26, then WinUI P20-27 before Avalonia P20-28 (which also removes the old dialog and writes the changelog). Not built: PostgreSQL system schemas (not read by the schema readers), opening a database from the popup, re-reading the list of databases. Owner feedback on the WinUI AOT build ("the popup should be resizable"), P20-29 (shared size rules + WinUI) then P20-30 (Avalonia) todo: bottom-right grip, 320 x 220 up to the window, size kept in memory for the session (not saved: no window or splitter size is saved yet), the popup never clipped by the window bottom. Owner report on the WinUI AOT build (a long indented GeoJSON in a `jsonb` cell is drawn over many rows), P20-31 ... P20-35 done: grid cells draw one line (line breaks and tabs collapse to one space, at most 500 characters, ellipsis at the cell edge; the full value is still what is edited, previewed and committed), then a long paste (from 100,000 characters) does its managed work off the UI thread and shows a `Pasting…` popup with an indeterminate bar. Order: P20-31 (shared rule + WinUI), P20-32 (Avalonia), P20-40 (bug found by the P20-31 drive: a multi-line text pasted into the in-place cell editor kept only its first line; the editor now keeps the exact value, shown read-only on one line, both heads), P20-33 (measure, Presentation), P20-34 (WinUI), P20-35 (Avalonia, README and changelog). Not built: cancelling a paste, minifying an applied JSON, pasting a multi-line text into one cell from the grid (still split into rows). Owner request 2026-11-24 (DataGrip's auto-refresh clock), P20-36 ... P20-39 done: a query tab re-runs its last run every `5 s`, `10 s`, `30 s`, `1 m`, `5 m` or a custom 1 ... 3600 s, chosen from a clock menu before `Stop` (default `Disabled`, per tab, in memory only); only a run whose statements are all read-only and completed without error can refresh; the refresh writes no history, prompts nothing, keeps the old results on screen until the new ones are ready and keeps the result tab, filters, search, sort, selection (by row index), scroll and chosen widths; it pauses (never discards) while grid edits are pending or a value is being edited, while the transaction failed or the session is busy, and while the tab is hidden; it stops on the first failed refresh (lost connection: the error shows once), on `Stop`, on a non-refreshable run and on tab close. Order: P20-36 (refresh path), P20-37 (timer), P20-38 (WinUI), P20-39 (Avalonia, README, changelog). Not built: saving the interval, keeping the selection on the same database row, a countdown, retry after an error.
- Branch: implement phase 20 on the branch `phase-20-verification-and-multi-delete`; do not create another branch.
- Order: P20-01 first (every drive card uses it); P20-02 and P20-03 are independent. Feature: P20-04, P20-05, P20-06, then WinUI P20-07 before Avalonia P20-08; P20-09 needs only P20-04. Drives, WinUI before Avalonia: P20-10, P20-11, P20-12, P20-13, P20-14 (needs P20-03), P20-15 (needs P20-02), then P20-16 (after P20-10), P20-17 (after P20-14), P20-18 (after P20-11 and P20-12), P20-19 (after P20-13), P20-20 (after P20-15). Last P20-21 (docs).
- Riskiest cards: P20-05 (every write must go through the confirmation and the session transaction; MySQL and Oracle are not atomic), P20-07 (WinUI `TreeView` multi-select with a custom item template: spike and stop rule, fallback is a picker dialog), P20-01 (keys must never reach another program: foreground check), P20-11 and P20-18 (largest matrices: record `not driven (time)` rather than stretch a claim). Docker-gated cards need Podman ([verification-recipe.md](phase-11/verification-recipe.md)). Bugs found by the verification cards too big for the card get `P20-22` onwards (added to this index).
- Known gap not fixed here: `DdlGenerators.UsesTransactionalDdl` treats Oracle as transactional DDL (only MySQL is not); P20-05 reports what the Oracle bridge does.

#### Left open by phase 20 (owner's list to scope a later phase)

Everything below was **not driven or not verified**; nothing here is claimed as working. Details per card are in each card's Done notes and in [ADR 0017](../adr/0017-verification-and-multi-delete.md).

1. Bugs carded: P20-22 done, P20-23 done: (untouched SQLite table reports changes in the designer).
2. Bug without a card: possible WinUI native crash (`0xc0000374`) after opening the connection edit dialog twice or right-clicking the explorer right after saving it (P20-14) (P22-02: not reproduced on 09d0df4).
3. Multi-delete (Avalonia driven by P22-23: selection, Delete, confirmation, cancel, refusal, Production on SQLite; bugs P22-27, P22-28; still open there: single-table menu, Manual mode, designer tab); on WinUI (WinUI driven by P22-22) Delete, confirmation, cancel, Production and light are now driven on SQLite; still open: single-table Production menu (row 11), designer tab closing (row 17), MySQL/PostgreSQL rows; Production, open transaction, MySQL and SQLite rows are only covered by tests ([checklist](../verification/multi-delete.md), all boxes empty).
4. English and light theme: not driven on most screens (P20-03, P20-10 ... P20-20); dark theme not driven on the Avalonia PostgreSQL screens (P20-17), the Avalonia grid filter and palette (P20-18) and the Avalonia home (P20-20).
5. P20-10: the WinUI import wizard (M10) past step 1 and the 37 / 3 outcome (WinUI driven by P22-22, English light; dark/French not driven); re-ticking the startup check through the UI.
6. P20-13 (WinUI): the ER diagram (M08), the designer issue badges, `Appliquer`, pressed and menu pointer-over states. P20-19 (Avalonia): `Appliquer`, the `MODIFIEE` tag, the `Exporter` and context menus (popups are invisible to the capture tools), pressed and hover states.
7. PostgreSQL screens (P20-14, P20-17): the Avalonia privilege matrix, toggle and apply, the `archive` cut notice, Production dialogs of Apply and `Terminer la session`, `Annuler la requête`, session sort and filter, plan rows (`Expliquer` / `Analyser`), the `Failed` transaction variant, comparison with the M11 / M12 PNGs, `visual-spec.md` sections 17 and 18.
8. Grid filter, palette, completion (P20-11, P20-12, P20-18): WinUI filter steps 11, 12, 19 ... 25; Avalonia filter steps 3 ... 6, 9, 11 ... 14 and palette steps 18 ... 25; completion Tab, Escape, snippets, keyword case, other engines, 5,000 tables.
9. P20-15 / P20-20: dark theme over a light system (cannot switch the system), grid filter, palette, cell editor and ER in light on WinUI, AltGr chords, `Valider` and `Déconnecter` branches of the close question, tab close variants, narrow window, the other `transactions.md` rows.
10. P20-16: Avalonia M09 English, M10 light and its conflict and cancel paths, the Production confirmation of the compare script.
11. P20-03: the Avalonia head against the PostgreSQL scenario (password dialog not driven).
12. Never run on Linux or macOS. Oracle multi-drop not proved. The WinUI AOT and Avalonia AOT publishes show only the four baseline warnings (third-party, not re-evaluated against newer packages).
13. Design differences found and left: see the Notes of `docs/verification/new-screens.md`, `grid-filter-palette.md`, `completion.md` and the P20-16, P20-17 and P20-19 Done notes (clipped legends, truncated columns, missing mockup elements, LoomEditor find widget in English, popup cut at the window edge).
14. Tooling wish: a `-Process PickerHost` mode and a modifier click in `Drive-Window.ps1`; names for the unnamed controls.

#### Cross-engine schema compare: what it would need (not planned; listed so the owner can scope a later phase)

Today compare is structure only and between two databases of the same dialect ([ADR 0015](../adr/0015-remaining-mockups.md): `SchemaComparer`, `MigrationScriptBuilder`). Comparing SQLite with PostgreSQL, for example, would need at least:

1. A neutral type model and a mapping between the dialects' column types (`docs/column-types.md`, `DataTypeCatalog`): length, precision, signedness, auto-increment, boolean, date-time with and without zone, JSON, UUID, enums; lossy mappings flagged with a warning and a choice when a type has several targets.
2. Identifier rules per dialect: case folding, quoting, length limits, reserved words (P19-01 covers quoting), schemas versus databases (MySQL puts the database name in `TableInfo.Schema`, SQLite has no schema), and what "the same table" means across engines.
3. Normalization of defaults, check constraints, generated columns, index kinds and options, collations, unique constraints versus unique indexes, so equal things compare equal.
4. A comparer over the neutral model with an "equivalent under mapping" verdict instead of strict equality, and an explanation of each difference.
5. A migration script builder per target dialect (today the builder and the DDL generators emit from a same-dialect `TableDesign`): features the target lacks (no `ALTER COLUMN` on SQLite means a table rebuild, no enums on SQL Server, transactional DDL differences) and an order that respects foreign keys.
6. The UI: a dialect pair picker, a mapping review step (accept or override each type mapping), with the production confirmation and the transaction rules unchanged.
7. Tests: a round trip per ordered dialect pair on real engines (Docker-gated for three of them) with a golden set of tricky tables; about twelve pairs, so a first phase should take one pair (SQLite to PostgreSQL is the likeliest) and only tables, columns, primary and foreign keys, and indexes.
8. Decisions to take first: one-way (source to target script) or two-way, whether lossy type changes need a blocking confirmation, and which pair comes first.

The first phase of this list (one pair, SQLite to PostgreSQL, tables, columns, primary and foreign keys, indexes) is carded in phase 21: P21-67 ... P21-72 (first pair built by P21-67 ... P21-72; the other pairs stay open, owner to choose next, for example PostgreSQL to SQLite or MySQL to PostgreSQL).

### Phase 21 - Competitive gaps (DBeaver / DataGrip)

**Owner-requested ideas, not yet scheduled.** On 2026-11-27 the owner compared SQuilL with DBeaver and DataGrip and asked to turn every missing feature into cards, to be developed later. No card is started before the owner picks it; picking a subset is expected. Shared rules: [recipe.md](phase-21/recipe.md) (tests first, writes through the runner and the production confirmation, head drives on the published exe, the last head card of a feature writes the README and changelog lines: there is no separate docs card).

Goal: close the gaps found in the comparison, each card scoped to what is really missing. Already there and only extended: MariaDB (a profile flag and a tile exist, never tested: P21-01, P21-02), Oracle (proof of concept through a bridge process: P21-03 ... P21-09), TLS modes and the OS keychain stores (`TlsMode`, DPAPI / libsecret / Keychain: P21-16 ... P21-21 add certificate files, a proxy and password sources), named parameters with the input panel (`:name`, `@name`, `$name`, P18-30: P21-29 adds `${name}` text variables and per-connection values), running a script (`Ctrl+Shift+Enter` stops at the first error, one result per statement: P21-30 ... P21-32 add the report, error positions and the policy), copy as TSV, CSV/JSON export and `Script as CREATE TABLE` (P21-39, P21-40 add the other formats and DML templates), the JSON preview capped by P20-43 (P21-51 ... P21-53 add a lazy tree over the whole value), column value counts of the column menu (P21-63, P21-64 add statistics), the PostgreSQL privileges screen (P21-73 ... P21-77 add user and role management and MySQL / SQL Server), the cross-engine compare analysis above (P21-67 ... P21-72 build its first pair) and the collapsible right panel of `docs/ideas.md` (P21-84, P21-85).

- Order (groups are independent of each other unless a dependency says otherwise; inside a group: shared Core / Sql / Platform / Presentation card first, then WinUI, then Avalonia):
  1. Engines and connections: MariaDB P21-01 -> P21-02; Oracle P21-03 -> P21-04, P21-05 (independent) -> P21-06, P21-07, P21-08 -> P21-09; Informix P21-10 (proof of concept, decides P21-11) -> P21-11 (split by the owner decision of 2026-11-27 into P21-103 -> P21-104 -> P21-105 -> P21-106) -> P21-12; reports P21-13 (after P21-10), P21-14, ADR P21-15 (after P21-10); TLS files P21-16 -> P21-17; proxy P21-18 -> P21-19; password sources P21-20 -> P21-21.
  2. SQL editor: P21-22 -> P21-23 -> P21-24 -> P21-25 (definition and usages); P21-22 -> P21-26 -> P21-27 -> P21-28 (rename); P21-29 (template variables); P21-30 -> P21-31 -> P21-32 (script report); P21-33 -> P21-34 (also after P21-27) -> P21-35 -> P21-36 -> P21-37 -> P21-38 (files, bookmarks, Git); P21-39 -> P21-40 (copy as, script as).
  3. Data: P21-41 -> P21-42 (foreign key navigation, after P21-40) -> P21-118 -> P21-119 -> P21-121 -> P21-122 -> P21-120 (foreign key button inside the cell, owner-requested 2026-12-04; P21-121 and P21-122 are bugs found by the P21-119 drive, listed before P21-120 in the table so they run first); P21-123 (parameters panel crash found by the P21-121 drive) and P21-124 (MySQL / MariaDB dump restore, found by P21-98), listed before P21-86 in the table so `next-task` picks them before the Linux / macOS and AI cards; P21-43 -> P21-44 -> P21-45 -> P21-46 -> P21-47 (data compare); P21-48 (after P21-44) -> P21-49 (after P21-30) -> P21-50 (dump, restore, DDL export); P21-51 -> P21-52 -> P21-53 (JSON tree); P21-54 -> P21-55 -> P21-56 (hex, image); P21-57 (after P21-51) -> P21-58 -> P21-59 (geometry); P21-60 -> P21-61 -> P21-62 (charts); P21-63 -> P21-64 (statistics); P21-65 -> P21-66 (test data).
  4. Administration and project: P21-67 -> P21-68 -> P21-69 -> P21-70 -> P21-71 -> P21-72 (cross-engine compare, first pair); P21-73 -> P21-74 -> P21-75 -> P21-76 -> P21-77 (users and roles); P21-78 -> P21-79 -> P21-80 (keymap); P21-81 -> P21-82 -> P21-83 (custom themes); P21-84 -> P21-85 (collapsible right panel); P21-115 -> P21-116 -> P21-117 (result header redesign, owner-approved 2026-12-04); P21-86 -> P21-87, P21-86 -> P21-88 -> P21-89 (Linux and macOS, never run so far).
  5. Low priority: P21-90 (local history, after P21-33), P21-91 (issue tracker link).
  6. **AI assistant last** (owner: "assistant IA en dernier"): P21-92 -> P21-93 -> P21-94 (also after P21-30) -> P21-95 -> P21-96, after every other card the owner picks. Bug cards and split cards found by any P21 card are numbered `P21-97` onwards but scheduled before the AI cards.
- Decision cards that can rewrite later cards: P21-10 (Informix driver: if the verdict is the bridge or an own ODBC layer, P21-11 is rewritten first), P21-15 (drivers without rebuilding: an ADR only; adding a DLL at runtime is impossible in process under Native AOT), P21-13 and P21-14 (reports only).
- Riskiest cards: P21-03 (two threads in the Oracle bridge), P21-10 (IBM driver under Native AOT, licence, native `clidriver`), P21-22 / P21-26 (a wrong resolution edits a script silently: skip rather than guess), P21-43 (ordering and collations in the merge), P21-49 (external tools, password only through the environment), P21-51 (large GeoJSON values, lazy nodes), P21-78 ... P21-80 (every hard-coded key moved), P21-82 / P21-83 (runtime brush mutation), P21-86 / P21-88 (first run ever on Linux and macOS), P21-93 (the preview must be exactly what is sent).
- Not built (stays out even after phase 21): adding drivers at runtime in process, NoSQL in the SQL query tab, map tiles from online servers (privacy), Git push / branches, data compare across dialects or several tables in one run, cross-engine pairs other than SQLite or MySQL to PostgreSQL (the MySQL pair was added by P22-12 ... P22-14), Vault over HTTP (an external command covers it), user-defined copy extractors, AI that runs statements on its own.

### Phase 22 - Bug fixes, owner ideas and the next engines

Goal: fix the bugs the repository records, finish what phase 21 left half-built, and build the owner's noted ideas that are ready: the DBeaver profile import (`docs/ideas.md`), the second cross-engine compare pair, ClickHouse as a read-only engine, and the DB2 proof of concept. Sources: `docs/ideas.md`, the "Left open by phase 20" list above, the Done notes of P21-95, P21-96 and P21-124, ADR 0017, [other-engines.md](../poc/other-engines.md). Shared rules: the [phase 21 recipe](phase-21/recipe.md) (tests first, writes through the runner and the production confirmation, head drives on the published exe, engine and proof-of-concept rules, privacy rules); no separate recipe for this phase. The Linux / macOS cards of phase 21 (P21-86 ... P21-89, P21-111) stay on hold and are not part of this phase.

- Branch: implement phase 22 on the branch `feat/competitive-gaps`; do not create another branch.
- Order (groups are independent unless a dependency says otherwise; inside a group: shared Core / Sql / Platform / Presentation card first, then WinUI, then Avalonia):
  1. Bugs first: P22-01 (DPAPI delete on a missing folder, `docs/ideas.md`), P22-02 (WinUI native crash `0xc0000374`, after P22-01), P22-03 (MySQL view bodies in a dump, P21-124 follow-up), P22-04 (AI button over the mode buttons, P21-95 known limit).
  2. Tooling: P22-21 (`Drive-Window.ps1` picker mode and modifier click, "Left open by phase 20" item 14), listed before the cards that need it.
  3. AI assistant leftovers: P22-05 -> P22-06 -> P22-07 (the sample rows switch that does nothing today, the fix diff rows never drawn).
  4. DBeaver import: P22-08 -> P22-09 -> P22-10 (also after P22-21) -> P22-11.
  5. Cross-engine compare, second pair MySQL to PostgreSQL: P22-12 -> P22-13 -> P22-14 (no head code: the views are pair-agnostic).
  6. ClickHouse, read-only: P22-15 -> P22-16 -> P22-17a -> P22-17b -> P22-18 -> P22-17c -> P22-19, then P22-24 (P22-17 was split in three: dialect and registration, write gates, query-flow proof; P22-17b follows P22-17a directly; P22-17c runs after P22-18, which fixed its `@who` parameter step, and also fixes the ClickHouse affected-row count; P22-19 does not need P22-24, its drive runs plain selects).
  7. DB2: P22-20 (decision card; its report proposes the provider cards, written after the owner reads it).
  8. Verification left open by phase 20: P22-22 (WinUI multi-delete, M10 past step 1) -> P22-23 (Avalonia multi-delete).
- Decision cards that can rewrite later work: P22-20 (DB2 verdict), P22-02 (may close as not reproduced).
- Riskiest cards: P22-17b (every write path must refuse on ClickHouse before sending anything; flows without transactional DDL never call `BeginScopeAsync`, so the gate is at each entry and a source-scan test keeps the list complete), P22-08 (DBeaver's format is not versioned; passwords are never imported), P22-12 (the comparer's mappers were hard-coded; the SQLite pair must behave exactly as before), P22-02 (heap corruption far from its cause). Bugs found by any P22 card too big for it get `P22-24` onwards (added to this index).
- Not built (and why): Snowflake and BigQuery (no account or project to test with; [other-engines.md](../poc/other-engines.md): no cards before the owner has one), MongoDB and Redis (feasibility reports done in P21-14, [nosql.md](../poc/nosql.md); NoSQL stays out until the owner puts it in scope), PostgreSQL to SQLite and the other compare pairs (need a table-rebuild script builder), DB2 provider cards (after P22-20), binding a text-hint parameter value against a typed PostgreSQL column (P21-123 follow-up, needs an owner decision on untyped binding), the remaining "Left open by phase 20" drives other than items 3, 5 and 14.

### Phase 23 - AI assistant UI designed like Yaapic's

Goal: **keep every function of the AI assistant** (phase 21 P21-92 ... P21-96, phase 22 P22-05 ... P22-07) and redraw it the way the assistant of the owner's other app, Yaapic, is drawn. Sources, read-only: `D:\yaapic\docs\adr\0035-ai-assistant.md`, `0036-ai-privacy-and-providers.md`, `D:\yaapic\docs\screenshots\m9-ai\*.png` (WinUI, dark and light), `D:\yaapic\docs\tasks\milestone-9-ai\M9-76 ... M9-88`, `D:\yaapic\src\Yaapic.App.WinUI\Views\AssistantPanelView.xaml`, `AiPreviewDialog.xaml`, `AiSettingsDialog.xaml`, `ProposalReviewDialog.xaml`, `Presentation\AssistantMap.cs`, `Services\WinUIAssistantDialogs.cs`, `MainWindow.xaml`, `src\Yaapic.Localization\strings.*.json`. Yaapic has **no Avalonia assistant** (M9-86 / M9-87 are `todo`): the Avalonia cards mirror SQuilL's WinUI result. Shared rules: the [phase 21 recipe](phase-21/recipe.md) (tests first, head drives on the published exe against a local fake server, never a real key, the last head card writes README and changelog).

- Branch: implement phase 23 on `feat/competitive-gaps`; do not create another branch.
- Order: P23-01 (Presentation, with a small Platform part) -> P23-02 (WinUI panel) -> P23-03 (WinUI preview, review, settings) -> P23-04 (Avalonia panel, after P23-02) -> P23-05 (Avalonia dialogs and settings, docs, catalog clean-up).
- Rules that do not move (SQuilL's, stronger than or equal to Yaapic's): nothing is sent without the exact preview and the `Send` button (`Enter` never sends; Yaapic's "preview each message" off switch is not adopted); Production connections never send sample rows and redact SQL literals; the assistant never runs SQL (insert, replace and apply only change the editor text, one undo step); the API key lives only in `ISecretStore`; no call without a user action. WinUI AOT: no `ItemsSource`, items built in code, no `Application.Current.Resources[...]` brush lookup.
- Licence: Yaapic is MIT (`D:\yaapic\LICENSE`, "Copyright (c) 2026 Yaapic"). **Nothing is copied**: no file, XAML, code or asset; Yaapic's FluentIcons `Sparkle` is not used (SQuilL draws its own `SquillIconSparkle`). The layout, the order of the elements and the shape of a few texts are reimplemented in SQuilL's code-built controls, tokens and `UiText`. Should a later card copy Yaapic code, it must keep the MIT notice with it.

#### What differs, and the decision

| Area | Yaapic | SQuilL today | Decision |
|---|---|---|---|
| Placement | Panel docked on the right of the main area, beside the request tabs, full height; only in the Requests section | Panel under the editor of the query tab (with the conflict and parameters panels), reply capped at 260 px | **Adopt**: right column of the query tab view, spanning editor and results, below the query toolbar (P23-02, P23-04) |
| Open state and width | One panel per window; starts closed; width 380 (300 ... 640) saved in `PaneWidths.Assistant` | `IsOpen` per tab; no width | **Adopt** one open state for all query tabs and the 380 / 300 ... 640 width, **session only** (SQuilL saves no splitter size; open question 5) |
| Conversation scope | One conversation per workspace window, last 20 messages sent | One per query tab, last 12 messages sent, only the last reply shown | **Keep** per tab and 12 (each tab has its own connection and schema); **adopt** the visible transcript |
| Toolbar entry | Sparkle icon button in the title bar, visible even when off | Text button `AI` in the query toolbar, hidden while off, hidden at the most compact toolbar level | **Adopt** icon button (new `SquillIconSparkle`), visible while off, active background when open; **keep** it in the query toolbar (it acts on the tab) |
| Shortcut | `Ctrl+Shift+I` toggles | none | **Adopt** `assistant.toggle`, Global, `Ctrl+Shift+I` (free in the keymap) |
| Palette | "Toggle assistant", "AI assistant settings...", "New request from description..." (only when ready) | `assistant.generate` / `explain` / `fix`, shown even when off | **Adopt**: add toggle and settings; the three actions only while ready |
| Quick actions | Explain on the response panel and the send error banner, Generate tests, Write description; hidden (not disabled) when not ready | `Generate`, `Explain`, `Fix error` buttons beside the prompt, disabled when not ready | **Adopt** hidden-when-not-ready: `Explain` and `Fix error` as small buttons on the chips row, `Fix with AI` on the failed statement's message result; Generate is the input's `Send` |
| Editor context menu | none for the assistant | none (LoomEditor has no SQuilL context menu) | **Keep** none (open question 8) |
| Header | "Assistant", "{provider} - {model}" muted, New conversation (+), Settings (gear), Close | "AI assistant", busy ring, Close | **Adopt** provider line (localized provider label, not the enum name) and the three icon buttons (`SquillIconPlus`, `SquillIconSettings`, `SquillIconClose`); **keep** the title "AI assistant" (open question 7) |
| Off / not ready | Only "The AI assistant is off for this workspace. Nothing is sent anywhere until you turn it on." and an accent `Set up...` | Reason text + `Settings...` link above a disabled prompt and disabled buttons | **Adopt**: only the reason and `Set up...` (opens Settings on the AI page) |
| Messages | User right-aligned in the raised fill, assistant full width without fill, system lines muted italic, ring while answering | Only the last reply as prose and SQL boxes | **Adopt** all four kinds (P23-01 `Entries`) |
| Code blocks | Language label + Copy above a read-only code editor sized to content (max 360) | Mono text in a box with `Insert`, `Replace selection`, `Copy` (and `Apply fix`) below | **Adopt** the header row (label `SQL` + ghost buttons) and the 360 px cap; **keep** the three actions inline (open question 3) |
| Proposals and review | Fenced blocks become proposal cards (accent border) with `Review...`; a review dialog shows the diff and Replace / Append / Apply | Fix: two diff panes above the reply and `Apply fix` | **Adopt** for the fix: proposal card + `Review...` + review dialog with the two panes and `Apply fix`; check the diff direction reported reversed in P22-07 |
| Context chips | "Active request: {name}", removable for the next message | `Include sample rows (5)` check box | **Adopt** a chips row: schema chip (connection name; Production colours and wording on Production), sample rows toggle chip (replaces the check box); the schema is always sent, so its chip is not removable |
| Input | Multi-line, `Ctrl+Enter` sends, `Send` accent swaps with `Stop` | One line, `Enter` builds the preview, `Generate` / `Explain` / `Fix error` / `Stop` | **Adopt** multi-line, `Ctrl+Enter` builds the preview, `Send` / `Stop` swap |
| Status line | "Tokens: {in} in, {out} out (conversation: ...)", "Tokens: unknown", optional cost | none (the reply carries the counts) | **Adopt** tokens; cost not adopted (open question 6) |
| Errors | System line with the provider message; `Retry in N s` from `Retry-After` | Red error text | **Adopt** the system line; retry not adopted (no `Retry-After` in SQuilL's exception; open question 6) |
| Streaming, Stop | Text streams in; Stop keeps the partial text marked "Stopped" | Whole reply at once; `Stop` cancels | **Keep** non-streaming; **adopt** the "Stopped" line |
| Preview | "Review what will be sent"; "To {host}, model {model}"; one expander per part with a checkbox and "{n} values hidden"; "Your text", "System prompt"; bold "{chars} characters, about {tokens} tokens, {n} values hidden"; Send and Cancel both accent | Same title; Production warning; size line with URL and model; one mono box with the whole text; note "Nothing is sent until you press Send." | **Adopt** header, expanders per part (read-only, from new `AssistantPayloadPart`s that cover the payload exactly), bold summary; **keep** the Production warning on top, the note, `Send` never default and `Enter` cancels; **not adopted**: part checkboxes (open question 2), "values hidden" (no redaction count), Yaapic's accent `Cancel` (a Yaapic defect) |
| Turn on | `Turn on` checks model and key, then a consent dialog (host, what is sent, never sent, preview first, retention or "stays on this machine"); `Turn off` without prompt | A toggle switch, no consent | **Adopt** status line + `Turn on` / `Turn off` + consent, asked at each turn on (no consent version stored; open question 9) |
| Settings container | Modal "AI assistant settings" dialog opened from the panel | A page of the Settings window | **Keep** the page, opened on the AI page from the panel and the palette (open question 1) |
| Providers | Presets (Anthropic, OpenAI, Ollama, LM Studio, Custom) fill the base URL; `Load models`; `Test connection` after "Contact {host}?" | Provider kind, base URL, model as free text; `Test` after its own preview | **Adopt** presets (plus Mistral, already named in SQuilL's provider label); **keep** SQuilL's `Test`; `Load models` not adopted (open question 6) |
| Key | Vault, masked with a peek icon, `Save key` / `Remove key`, hidden when no key is needed | `ISecretStore`, password box, `Save key` / `Remove key` | **Keep** the store; **adopt** peek and hiding the row for a local URL |
| Limits, cost, preview switch | Max output tokens, response excerpt, prices, "Show what will be sent before each message" | Max tables, sample rows switch | **Keep** SQuilL's; not adopted |

#### Theme tokens (Yaapic -> SQuilL, both heads)

| Yaapic | SQuilL |
|---|---|
| `YaapicSurfaceBaseBrush` (panel) | `SquillBgSurfaceBrush` |
| `YaapicSurfaceRaisedBrush` (user bubble, chip, proposal card) | `SquillBgRaisedBrush` |
| `YaapicBorderDefaultBrush` (panel edge, chip border) | `SquillBorderBrush` |
| `YaapicBorderSubtleBrush` (header line) | `SquillBorderSubtleBrush` |
| `YaapicAccentBorderBrush` (proposal card) | `SquillAccentBrush` |
| `YaapicTextPrimaryBrush` / `YaapicTextSecondaryBrush` | `SquillFgBrush` / `SquillFg2Brush` (notes `SquillFg3Brush`) |
| `YaapicDangerBrush` | `SquillDangerBrush` |
| (Production has no Yaapic equivalent) | `SquillEnvProdSoftBrush` / `SquillEnvProdBrush` on the schema chip |
| read-only `CodeEditorView` | mono text (`SquillFontMono`) in a `Border` `SquillBgBaseBrush` / `SquillBorderSubtleBrush`, corner 6 |
| `AccentButtonStyle` / `YaapicSubtleButtonStyle` / `YaapicIconButtonStyle` | WinUI `PrimaryButtonStyle` / `GhostButtonStyle` / `IconButtonStyle`; Avalonia classes `primary` / `ghost` / icon button |
| `YaapicBodyStrongTextStyle` / `YaapicBodySmallTextStyle` | SemiBold `SquillFgBrush` / 12 px `SquillFg2Brush` |
| FluentIcons `Add`, `Settings`, `Dismiss`, `Sparkle` | `SquillIconPlus`, `SquillIconSettings`, `SquillIconClose`, new `SquillIconSparkle` |

#### Texts (EN / FR; keys in `UiTextCatalogEn.cs` / `UiTextCatalogFr.cs`, added by P23-01)

| Key | EN | FR |
|---|---|---|
| `assistant.disabled` (changed) | The AI assistant is off. Nothing is sent anywhere until you turn it on. | L'assistant IA est désactivé. Rien n'est envoyé tant que vous ne l'activez pas. |
| `assistant.promptHint` (changed) | Describe the query you want (Ctrl+Enter to preview) | Décrivez la requête voulue (Ctrl+Entrée pour l'aperçu) |
| `assistant.toggleTip` | AI assistant ({0}) | Assistant IA ({0}) |
| `assistant.provider.openAi` / `assistant.provider.anthropic` | OpenAI-compatible / Anthropic | Compatible OpenAI / Anthropic |
| `assistant.providerLine` | {0} - {1} | {0} - {1} |
| `assistant.newConversation` | New conversation | Nouvelle conversation |
| `assistant.settings` | AI assistant settings | Paramètres de l'assistant IA |
| `assistant.setUp` | Set up... | Configurer... |
| `assistant.input` | Message to the assistant | Message à l'assistant |
| `assistant.working` | The assistant is answering | L'assistant répond |
| `assistant.stopped` | Stopped | Arrêté |
| `assistant.entry.explain` | Explain the statement at the caret | Expliquer l'instruction sous le curseur |
| `assistant.entry.fix` | Fix the error: {0} | Corriger l'erreur : {0} |
| `assistant.tokens` | Tokens: {0} in, {1} out (conversation: {2} in, {3} out) | Jetons : {0} en entrée, {1} en sortie (conversation : {2} en entrée, {3} en sortie) |
| `assistant.tokensUnknown` | Tokens: unknown | Jetons : inconnus |
| `assistant.chip.schema` | Schema: {0} | Schéma : {0} |
| `assistant.chip.production` | Production: text values hidden | Production : valeurs texte masquées |
| `assistant.chip.sampleRows` | Sample rows (5) | Lignes d'exemple (5) |
| `assistant.proposedFix` | Proposed fix | Correction proposée |
| `assistant.review` | Review... | Examiner... |
| `assistant.review.title` | Review the fix | Examiner la correction |
| `assistant.review.failed` | Failed statement | Instruction en échec |
| `assistant.fixWithAi` | Fix with AI | Corriger avec l'IA |
| `assistant.preview.header` | To {0}, model {1} | Vers {0}, modèle {1} |
| `assistant.preview.summary` | {0} characters, about {1} tokens | {0} caractères, environ {1} jetons |
| `assistant.preview.production` | This is a Production connection: text values in your SQL are replaced by '?'. Read the text below before sending it. | Connexion de production : les valeurs texte de votre SQL sont remplacées par '?'. Relisez le texte ci-dessous avant de l'envoyer. |
| `assistant.preview.part.request` / `.sql` / `.schema` / `.sampleRows` / `.database` / `.history` / `.system` | Your request / Current SQL / Schema ({0} tables) / Sample rows / Database / Earlier messages ({0}) / System prompt | Votre demande / SQL courant / Schéma ({0} tables) / Lignes d'exemple / Base de données / Messages précédents ({0}) / Prompt système |
| `assistant.settings.statusOn` / `statusOff` | The AI assistant is on / The AI assistant is off | L'assistant IA est activé / L'assistant IA est désactivé |
| `assistant.settings.turnOn` / `turnOff` | Turn on / Turn off | Activer / Désactiver |
| `assistant.settings.preset.custom` | Custom | Personnalisé |
| `assistant.settings.needModel` | Choose a model first. | Choisissez d'abord un modèle. |
| `assistant.settings.needKey` | Enter an API key first. | Saisissez d'abord une clé d'API. |
| `assistant.consent.title` | Turn on the AI assistant? | Activer l'assistant IA ? |
| `assistant.consent.sentTo` | The assistant will send data to {0}. | L'assistant enverra des données à {0}. |
| `assistant.consent.sentToLocal` | The assistant will send data to {0}, a server on this machine. The data stays on this machine. | L'assistant enverra des données à {0}, un serveur de cette machine. Les données restent sur cette machine. |
| `assistant.consent.sent` | What is sent: your request, the structure of the tables involved (names, columns, types, keys), the statement you work on and its error, and the earlier messages of the tab's conversation. Sample rows only when you allow them here and tick them for one request, never on a Production connection. | Ce qui est envoyé : votre demande, la structure des tables concernées (noms, colonnes, types, clés), l'instruction sur laquelle vous travaillez et son erreur, et les messages précédents de la conversation de l'onglet. Des lignes d'exemple seulement si vous les autorisez ici et les cochez pour une demande, jamais sur une connexion de production. |
| `assistant.consent.neverSent` | What is never sent: connection passwords, the API key, the query history, other tabs and files from disk. On a Production connection, the text values in your SQL are replaced by '?'. | Ce qui n'est jamais envoyé : les mots de passe des connexions, la clé d'API, l'historique des requêtes, les autres onglets et les fichiers du disque. Sur une connexion de production, les valeurs texte de votre SQL sont remplacées par '?'. |
| `assistant.consent.preview` | You see exactly what will be sent before each request, and nothing is sent unless you press Send. The assistant never runs SQL. | Vous voyez exactement ce qui sera envoyé avant chaque demande, et rien n'est envoyé sans que vous appuyiez sur Envoyer. L'assistant n'exécute jamais de SQL. |
| `assistant.consent.retention` | The provider's own retention and training policy applies; SQuilL does not control it. | La politique de conservation et d'entraînement du fournisseur s'applique ; SQuilL ne la contrôle pas. |
| `palette.action.assistant.toggle` / `keymap.action.assistant.toggle` | Show or hide the AI assistant | Afficher ou masquer l'assistant IA |
| `palette.action.assistant.settings` | AI assistant settings... | Paramètres de l'assistant IA... |

Kept as they are: `assistant.title`, `assistant.noKey`, `assistant.noSql`, `assistant.noFailure`, `assistant.changed`, `assistant.explain`, `assistant.fix`, `assistant.send`, `assistant.insert`, `assistant.replace`, `assistant.copy`, `assistant.apply`, `assistant.sampleRowsTip`, `assistant.preview.title`, `assistant.preview.note`, the other `assistant.settings.*` keys. Removed by P23-05 once unused: `assistant.button`, `assistant.settingsLink`, `assistant.sampleRows`, `assistant.preview.size`, `assistant.settings.enableTitle`, `assistant.settings.enableDesc` (and `assistant.generate` if nothing reads it).

#### Open questions for the owner (defaults used by the cards until answered)

1. Settings as a modal dialog opened from the panel (Yaapic) or the existing page of the Settings window? Default: the page, opened on the AI page from the panel and the palette.
2. Let the user untick parts in the preview (Yaapic's checkboxes)? Default: no; only sample rows is optional, chosen with the chip before the preview (removing the schema would make answers worse and change the payload rules).
3. Should `Insert` and `Replace selection` go through a review dialog too (Yaapic reviews every proposal)? Default: no, only the fix; both are one undo step and never run SQL.
4. One conversation per window (Yaapic) or per query tab (SQuilL)? Default: per tab.
5. Save the panel width across restarts (Yaapic) or keep it for the session (SQuilL saves no splitter size)? Default: session only.
6. Yaapic features that add function rather than design, not carded: streaming answers, `Retry in N s`, `Load models`, token cost with user prices, max output tokens, https-only base URL for remote providers. Default: none; any of them becomes a later card if wanted.
7. Panel title "Assistant" (Yaapic) or "AI assistant"? Default: "AI assistant" / "Assistant IA" (clearer next to SQL completion).
8. An "Explain / Fix with AI" entry in the editor's context menu? Default: no (SQuilL has none and it needs a LoomEditor menu API).
9. Ask the consent again of users who turned the assistant on before phase 23? Default: no.

- Riskiest cards: P23-01 (the payload parts must cover the sent text exactly; the concatenation test is the guard), P23-02 (a right column narrows the toolbar and the result header; `Ctrl+Enter` is also `query.run`), P23-03 (one `ContentDialog` per `XamlRoot`: consent on the Settings window, preview and review on the main window).
- Not built: anything in open question 6, part checkboxes, a settings dialog, a conversation per window, an editor context menu entry, Yaapic's request / script / documentation proposals (no SQuilL equivalent).

### Phase 24 - AI assistant through a local AI CLI, and distinct Settings icons

Phase 24 also carries a third, independent owner request of 2026-12-15, **JSON text with LoomEditor** (P24-09 ... P24-11, section at the end of this phase).

Goal: two owner requests of 2026-12-15. (1) **Settings icons**: in both heads the Settings navigation shows the same "sun" (`SquillIconSettings`, a circle with eight rays) for three sections, Keymap, AI assistant and Advanced; each section gets its own icon from SQuilL's own line-icon set (keyboard, sparkle, sliders; new path strings, no package). (2) **AI CLI provider**: the assistant (P21-92 ... P21-96, redrawn by phase 23) can also answer through an AI command-line program the user already installed and signed in to (Claude Code, Codex, Gemini CLI or a custom command) instead of an API key. Sources: the code at `97eeb7a`, the phase 23 cards, and `D:\yaapic` (read-only): **Yaapic has no CLI provider** (only the Anthropic and OpenAI-compatible HTTP APIs, `Yaapic.Core/Ai/AiProviderKind.cs`), so nothing is reused; its `ProcessSecretTool` follows the same no-shell pattern SQuilL already has. Shared rules: the [phase 21 recipe](phase-21/recipe.md) (tests first, head drives on the published exe, the last head card writes README and changelog); phase 23's rules that do not move apply unchanged (exact preview and `Send`, Production redaction, the assistant never runs SQL, no call without a user action).

- Branch: implement phase 24 on `phase-24-cli-assistant` (cut from `main` at `97eeb7a`); do not create another branch. P24-01 ... P24-03 can start at once. P24-04 onwards build on phase 23 (P23-01 ... P23-05, implemented on `feat/competitive-gaps`): once phase 23 is merged into `main`, merge `main` into this branch (a merge, never a rebase or a force-push) before P24-04. `SquillIconSparkle` is added by whichever of P23-02 / P24-01 (and P23-04 / P24-02) runs first; the merge keeps one copy.
- Order: icons P24-01 (WinUI) -> P24-02 (Avalonia, changelog line). CLI: P24-03 (process runner) -> P24-04 (provider, after P23-01) -> P24-05 (settings, presets, consent) -> P24-06 (readiness, errors, preview) -> P24-07 (WinUI, after P23-03) -> P24-08 (Avalonia, after P23-05; README, changelog, ADR 0020). Sizes: P24-01, P24-02 small; P24-03 small to medium; P24-04 medium (the largest); P24-05, P24-06 medium; P24-07, P24-08 medium (mostly the drive).
- Decisions (final, details in the cards): new provider kind `Cli`, `IAssistantProvider` unchanged; settings `CliCommand` (full path, found on `PATH` by `Detect`), `CliArguments` (template, only placeholder `{model}`), `CliTimeoutSeconds` (120, 10 ... 600); the request is the same privacy-filtered payload as the HTTP providers, flattened to one text (`AssistantCliPrompt.Format`) and written **only to standard input**, never as an argument; the preview shows that exact text plus the exact command line; the program runs through one shared Platform runner (P24-03: no shell, argument list, UTF-8 stdin without BOM, bounded output, timeout and cancel kill the process tree, a guard against unsafe arguments for `.cmd` / `.bat` shims) in a fresh empty temporary folder deleted afterwards; presets pass the flags that turn the CLI's tools off where the CLI has them (Claude Code) and say plainly where it cannot (Codex read-only sandbox, Gemini); the flags are checked with `--help` by P24-04 where a CLI is installed and are otherwise marked not verified; no key is stored (the CLI keeps its own sign-in); the settings page and the consent say that the CLI is a third-party program sending the text to its own service; changing the provider kind, the command or the arguments turns the assistant off until it is turned on again with the consent; failures (not found, failed or not signed in, timeout) are system lines in the panel; token counts are unknown for a CLI; tests use fake CLIs (PowerShell / `sh` scripts, `.cmd` files), never a real CLI or the network.

#### The three entries that share the sun

| Head | Entry | Where | Today | Target |
|---|---|---|---|---|
| WinUI | Keymap / AI assistant / Advanced | `Views/SettingsWindow.xaml.cs` lines 145-147 | `SquillIconSettings` | `SquillIconKeyboard` / `SquillIconSparkle` / `SquillIconSliders` |
| Avalonia | Keymap / AI assistant / Advanced | `Views/SettingsWindow.axaml` lines 107, 110, 113 | `SquillIconSettings` | `SquillIconKeyboard` / `SquillIconSparkle` / `SquillIconSliders` |

Appearance (`SquillIconView`), Editor (`SquillIconSnippets`) and Grid (`SquillIconTable`) keep theirs. The main window's settings button keeps `SquillIconSettings`.

#### Texts (EN / FR; added by P24-05 for the settings and consent keys, P24-06 for the panel and preview keys)

| Key | EN | FR |
|---|---|---|
| `assistant.settings.preset.customCommand` | Custom command | Commande personnalisée |
| `assistant.cli.command` | Command | Commande |
| `assistant.cli.detect` | Detect | Détecter |
| `assistant.cli.found` | Found: {0} | Trouvé : {0} |
| `assistant.cli.notFound` | {0} was not found. Install it, or type the full path of the program. | {0} est introuvable. Installez-le ou saisissez le chemin complet du programme. |
| `assistant.cli.needCommand` | Choose the command to run first. | Choisissez d'abord la commande à exécuter. |
| `assistant.cli.arguments` | Arguments | Arguments |
| `assistant.cli.argumentsDesc` | {model} is replaced by the model. The request is written to the program's standard input, never on its command line. | {model} est remplacé par le modèle. La demande est écrite sur l'entrée standard du programme, jamais sur sa ligne de commande. |
| `assistant.cli.timeout` | Time limit (seconds) | Délai maximal (secondes) |
| `assistant.cli.thirdParty` | This program is not part of SQuilL. It sends what you confirm to its own service, under its own account, terms and retention policy. SQuilL stores no key for it. | Ce programme ne fait pas partie de SQuilL. Il envoie ce que vous confirmez à son propre service, avec son propre compte, ses conditions et sa politique de conservation. SQuilL ne stocke aucune clé pour lui. |
| `assistant.cli.toolsWarning` | SQuilL cannot turn off this program's own tools. It runs it in an empty temporary folder, but the program may still read other files it can reach. | SQuilL ne peut pas désactiver les outils propres de ce programme. Il le lance dans un dossier temporaire vide, mais le programme peut encore lire d'autres fichiers accessibles. |
| `assistant.cli.turnedOff` | The command changed, so the assistant was turned off. Turn it on again to confirm the new program. | La commande a changé : l'assistant a été désactivé. Réactivez-le pour confirmer le nouveau programme. |
| `assistant.consent.sentToCli` | The assistant will run {0}, a program installed on this machine, and write the request to it. | L'assistant exécutera {0}, un programme installé sur cette machine, et lui transmettra la demande. |
| `assistant.consent.cliThirdParty` | This program is not part of SQuilL: it sends the text to its own service, under its own sign-in and terms. SQuilL runs it without a shell, in an empty temporary folder, and stops it after the time limit. | Ce programme ne fait pas partie de SQuilL : il envoie le texte à son propre service, avec sa propre connexion et ses conditions. SQuilL le lance sans shell, dans un dossier temporaire vide, et l'arrête après le délai maximal. |
| `assistant.consent.cliTools` | SQuilL cannot fully turn off this program's own tools (reading files, running commands). | SQuilL ne peut pas désactiver entièrement les outils propres de ce programme (lecture de fichiers, exécution de commandes). |
| `assistant.cli.error.notFound` | The program {0} was not found. Check the command in the assistant settings. | Programme {0} introuvable. Vérifiez la commande dans les paramètres de l'assistant. |
| `assistant.cli.error.failed` | {0} ended with an error. If it asks you to sign in, run it once in a terminal, sign in, then try again. (new line) {1} | {0} s'est terminé en erreur. S'il demande une connexion, lancez-le une fois dans un terminal, connectez-vous, puis réessayez. (nouvelle ligne) {1} |
| `assistant.cli.error.timeout` | {0} did not answer within {1} s and was stopped. | {0} n'a pas répondu en {1} s et a été arrêté. |
| `assistant.preview.headerCli` | Through {0}, a program on this machine, model {1} | Via {0}, un programme de cette machine, modèle {1} |
| `assistant.preview.cliNote` | This program is not part of SQuilL: the text below is written to its standard input and sent to its own service. | Ce programme ne fait pas partie de SQuilL : le texte ci-dessous est écrit sur son entrée standard et envoyé à son propre service. |
| `assistant.preview.part.command` | Command | Commande |

Preset names `Claude Code (CLI)`, `Codex (CLI)` and `Gemini CLI` are product names and are not translated.

#### Open questions for the owner (defaults used by the cards until answered)

1. Pass the prompt as an argument for CLIs that cannot read standard input (a `{prompt}` placeholder)? Default: no, stdin only (no length limit, nothing in the process list, no `cmd.exe` parsing of schema or user text); such a CLI is not supported.
2. Let the user choose the CLI's working directory? Default: no, a fresh empty temporary folder per call, deleted afterwards.
3. Should a change of the HTTP base URL while on also turn the assistant off (as a CLI command change does)? Default: no, phase 23 behaviour for HTTP.
4. Allow an empty model for a CLI (use the CLI's default model)? Default: no, the model is required as for HTTP and every preset passes `{model}`.
5. User-defined environment variables for the CLI? Default: none; the CLI inherits SQuilL's environment, as the password command does.
6. Token counts and cost for a CLI (JSON output modes)? Default: not carded; the status line says "Tokens: unknown".
7. A `Browse...` file picker for the command? Default: no; `Detect` on `PATH` or a typed full path.
8. Allow `.cmd` / `.bat` shims (npm installs `claude.cmd`, `codex.cmd`, `gemini.cmd` on Windows)? Default: yes, with the argument guard of P24-03.
9. Redraw `SquillIconSettings` as a real gear, since it reads as a sun also on the main window's settings button? Default: no, only the three Settings entries change.
10. Time limit default and range? Default: 120 s, 10 ... 600.

- Riskiest cards: P24-03 (stdin and stdout must not deadlock; the kill must take the whole tree, `.cmd` shims start `cmd.exe` then `node`), P24-04 (the stdin text must equal the preview exactly; third-party flags drift with versions: verify with `--help` or mark not verified), P24-07 / P24-08 (drives with fake CLIs only; check that `Enter` in the preview starts nothing and that a timeout or `Stop` leaves no child process).
- Not built: streaming output, multi-turn tool use or agent mode, resuming a CLI session (`--continue`, `--resume`), model lists, reading "not signed in" from a CLI's output, signing in to a CLI from SQuilL, Linux and macOS drives (the code is portable), a configurable working directory, a prompt passed as an argument, a new icon package or font.

#### JSON text with LoomEditor (P24-09 ... P24-11)

Goal: in the cell preview pane of both heads, the `Text` side of a JSON value (beside `Tree`) is shown in the LoomEditor control with JSON colouring, line numbers, folding of objects and arrays, find (`Ctrl+F`) and a `Wrap lines` switch, instead of the plain text box; read-only or editable as the cell allows, applied through the existing `Apply`. Owner request of 2026-12-15.

- Order: P24-09 (Presentation, small) -> P24-10 (WinUI, medium, mostly the drive) -> P24-11 (Avalonia, medium; README and changelog). Independent of P24-01 ... P24-08: run before, between or after them; no phase 23 dependency.
- What the packages offer (both **0.7.0**, `Directory.Packages.props`; read in the package XML docs and embedded resources, not run): `LoomEditor.WinUI` and `LoomEditor.Avalonia` (the Avalonia head already uses LoomEditor for its SQL editor, not AvaloniaEdit) expose `LanguageId` (one of `BuiltInLanguages.Ids`), `IsReadOnly`, `WordWrap`, `LineNumbersEnabled`, `FoldingEnabled` (indentation folding), `MinimapEnabled`, `StickyScrollEnabled`, `TabMovesFocus`, `Theme` (`EditorTheme.Light` / `Dark`), `ResetText` and a find widget; `LoomEditor.TextMate` embeds TextMate grammars including `json`, `xml`, `sql` and `yaml`, with Oniguruma native libraries for win, linux and osx. No `Dispose` API. Both head cards stop and report if the package does not deliver a step in the published exe; no workaround.
- Decisions (final, details in the cards): the decision is in `CellPreviewViewModel` (`PreviewTextLanguage { PlainText, Json }`, `TextLanguage`, `UseHighlightedText`, both set only when a cell is shown, never while typing); only JSON that parses is highlighted (an invalid value stays in the box); the text is pretty-printed as today; a parsed JSON up to `MaxHighlightedChars` = 1,000,000 characters is shown whole (no 10,000-char head: those caps were measured on the native box), above it today's head, notice and `Show all` on the plain box stay; no new abstraction in Presentation or Platform: each head hosts a small `JsonTextView` over the package control in its pane, lazily created once per pane and cleared when unused or closed; editing writes back `Text`, so `Apply`, `Format`, the error line and the dirty state are unchanged; copy and paste are the editor's own for a highlighted value (the whole-value copy hook and the long-paste popup stay on the box); the editor follows the light / dark base theme like the SQL editor; WinUI from the NuGet package only, never `D:\LoomEditor`; no `ItemsSource`, no reflection, no WebView.

##### Texts (EN / FR; added by P24-09)

| Key | EN | FR |
|---|---|---|
| `preview.wrap` | Wrap lines | Retour à la ligne |

##### Open questions for the owner (defaults used by the cards until answered)

1. Pretty-printed or as stored in the editor? Default: pretty-printed, as today (indentation folding needs it); a "pretty / as stored" switch is a later card if wanted.
2. Size cap for the highlighted editor? Default: 1,000,000 characters of pretty text, measured by P24-10 and lowered there if 1 MB takes clearly more than 500 ms to show.
3. Remember `Wrap lines` across restarts? Default: no, per result for the session.
4. Editor chrome in a narrow pane: line numbers and folding on, minimap and sticky scroll off. Default: as listed.
5. Colours from SQuilL's custom theme presets? Default: no, LoomEditor's light / dark themes, as the SQL editor.
6. Optional later cards, not written: XML highlighting (needs XML detection and an `xml` column kind), SQL text in cells (view or routine bodies, `sql` grammar), LoomEditor in plain-text mode for long non-JSON text (would lift the 10,000-char head for all text), a context menu on the editor (copy value / path as the tree has).

- Riskiest card: P24-10 (first use of the TextMate JSON grammar in a published AOT exe; the normalized-text guard must stop `ResetText` from resetting the caret on each keystroke; two editors per query tab).
- Not built: anything in open question 6, persisted wrap, Linux and macOS drives.

### Phase 25 - Connection resilience (lost connections must not crash the app)

Owner report of 2026-12-15: "after some idle time the connections to the databases seem to be closed, and the slightest operation then crashes the app". Investigation, root causes with file:line evidence, the reproduction matrix (real containers, published AOT exes of both heads) and the exception audit: [phase-25/investigation.md](phase-25/investigation.md).

- Root causes, in order: (1) `IDatabaseConnection.ServerVersion` throws once the driver marked the connection dead and both status bars read it on every tab property change, so the first operation after an idle drop ends the process (reproduced in both heads, stack trace in the investigation); (2) no last-resort handler: WinUI never sets `Handled` and its dispatcher exceptions bypass `Application.UnhandledException` (stowed `0xC000027B`, empty `crash.log`), Avalonia has no handler at all; (3) uncaught provider exceptions in explorer refresh, monitor actions and the MySQL transaction probe; (4) a lost connection with an open transaction blocks Disconnect forever. Nothing keeps connections or SSH tunnels alive and nothing reconnects.
- Branch: `phase-25-connection-resilience`, cut from `main` at `9fac241`; one signed commit per card, pushed.
- Order: **P25-01 first** (it alone removes the crash the owner sees; small) -> P25-02 -> P25-03 (WinUI) -> P25-04 (Avalonia); P25-05 -> P25-06; P25-07 (after P25-02); P25-08 -> P25-09 -> P25-10; P25-11 (after P25-01, independent of the rest); P25-12 -> P25-13 (WinUI) -> P25-14 (Avalonia, docs) -> P25-15 (verification). Sizes: P25-01, P25-02, P25-04 small; P25-03, P25-05, P25-06, P25-07, P25-11, P25-12 medium; P25-08, P25-09, P25-10 medium to large (the riskiest); P25-13, P25-14 medium (mostly the drives); P25-15 medium.
- Decisions (final, details in the cards): `ServerVersion` captured at open; one shared crash log and an `UnexpectedErrorReporter` (one dialog at a time, repeats collapsed, fatal types still end the process); WinUI wraps the UI `SynchronizationContext`, Avalonia handles `Dispatcher.UIThread.UnhandledException`; `IConnectionHealth` (`IsBroken`, `IsConnectionLost(Exception)`, `PingAsync`) per engine, classified by exception type and documented error codes, plus `ConnectionLostException`; a session has a `Connected / Lost / Reconnecting` state, nothing is sent to a lost connection, the open transaction is reported as rolled back by the server and Disconnect never blocks, pending grid edits are kept and can be saved after Reconnect; Reconnect reopens the same `ConnectionSession` in place (fresh secrets, new SSH tunnel, derived databases), server-side session state (temp tables, `SET`, `USE`, the transaction) is not restored and the user is told; a session idle for more than 5 minutes is pinged before use and reconnected automatically (not for `Ask` passwords, not after a loss with an open transaction); only idempotent reads are retried once, never writes, scripts, manual-mode statements or anything in a transaction; keep-alive 60 s by default (Npgsql `KeepAlive` + TCP keepalive, MySqlConnector `Keepalive`, SSH.NET `KeepAliveInterval`, proxy socket keepalive; SqlClient keeps its own keepalive and transparent reconnect); tests use a `FlakyProvider` that loses its connection on demand and container tests that kill sessions server-side.

#### Open questions for the owner (defaults used by the cards until answered)

1. Reconnect automatically when a lost connection is detected? Default: yes, once, only when no password prompt is needed and no transaction was open; a setting turns it off.
2. Idle period after which a session is pinged before use? Default: 5 minutes (one `SELECT 1` round trip, 5 s timeout); 0 disables it.
3. Keep-alive interval? Default: 60 s for every new and existing profile, overridable per profile, 0 = off.
4. Retry a read-only statement once after an automatic reconnect? Default: yes for a single read-only statement in auto-commit mode; never for a script, a write, `ANALYZE`, or anything in a transaction.
5. Keep pending grid edits across a loss? Default: yes, kept in the grid and saveable after Reconnect (the save re-checks rows as today).
6. Restore session settings (`search_path`, `USE db`, `SET` statements typed in a tab) after a reconnect? Default: no, the user is told they were reset.
7. Show the "Unexpected error" dialog for an exception that was logged but harmless? Default: yes, at most one at a time with repeats collapsed; the details go to `logs/crash.log`.
8. Oracle and Informix keep-alive (`SQLNET.EXPIRE_TIME`, ODBC options)? Default: not carded; the idle check of P25-10 covers them.
9. A background heartbeat per open session (a ping every minute even while idle) instead of the idle check? Default: no (traffic and server load for nothing while the user is away; keep-alive plus the check before use cover it).

- Riskiest cards: P25-03 (whether WinUI keeps the guarded `SynchronizationContext` across callbacks: the card stops with a report if not), P25-08 (marking lost from many catch sites without missing one; SQL Server must not be marked lost when SqlClient recovered), P25-09 (anything that cached `session.Connection` keeps the dead one), P25-10 (a read with side effects must never be retried).
- Not built: a heartbeat timer, restoring server session state, retrying writes, queuing operations during a reconnect, Oracle / Informix keep-alive, Linux and macOS drives.
