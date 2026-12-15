# SQuilL

SQuilL is a SQL client built on .NET 11 and Native AOT. The Windows head uses WinUI 3, the macOS/Linux head uses Avalonia. Both share one view-model layer (`Squill.Presentation`).

## Install

Download `SQuilL-stable-x64-Setup.exe` (or `SQuilL-stable-arm64-Setup.exe` when the release has it) from the [latest release](https://github.com/squillapp/squill/releases/latest) and run it: SQuilL installs for the current user in `%LOCALAPPDATA%\SQuilL` and keeps your data in `%APPDATA%\SQuilL`, also after an update or an uninstall. While the installer is unsigned Windows SmartScreen asks for a confirmation (*More info*, *Run anyway*).

Updates: nothing is checked until you choose a frequency (the first run asks once, Settings changes it); a banner offers a new version, *Download* fetches it in the background and *Restart to update* applies it, never without your click. The channel is Stable or Beta. Details, privacy and the release procedure: [docs/release.md](docs/release.md).

## Language and screens

The interface is French or English (Settings, applied after a restart; `SQUILL_LANGUAGE=fr|en|system` overrides it for one run). Phase 9 restyled both heads after the owner's mockups; per-screen status and known gaps are in [ADR 0006](docs/adr/0006-visual-conformance.md) and [docs/design/visual-spec.md](docs/design/visual-spec.md). No screenshots are included yet; capture them with the tools in [tools/visual](tools/visual/README.md).

Custom themes: Settings, Appearance, `Custom theme` applies a preset (`accent-green`, `accent-orange`, ...) or a JSON file of the themes folder (`Open themes folder`, or `Import...`) over the light or dark theme, live, in both heads. A file lists colour tokens (`{"base":"dark","colors":{"accent":"#FF8800"}}`); an invalid file is reported, a low text contrast only warns.

To add a UI string, add the same key to `UiTextCatalogFr` and `UiTextCatalogEn` (`src/Squill.Presentation/Localization`) and reference it with `{loc:Text}` / `Loc` or `UiText`; the Presentation tests fail on a missing key, an unused key or a hard-coded literal. Decisions: [ADR 0007](docs/adr/0007-localization.md).

## Supported databases

| Database | Driver | Native AOT verdict (see [docs/poc/aot-drivers.md](docs/poc/aot-drivers.md)) |
|---|---|---|
| SQLite | `Microsoft.Data.Sqlite` | compatible (publish and run); `e_sqlite3.dll` must ship next to the exe |
| PostgreSQL | `Npgsql` (`NpgsqlSlimDataSourceBuilder`) | compatible (publish only, not run against a server) |
| MySQL | `MySqlConnector` | compatible (publish only, not run against a server) |
| MariaDB | `MySqlConnector` (same driver as MySQL) | compatible as MySQL; run against `mariadb:11.4` in the tests |
| Oracle | `Oracle.ManagedDataAccess.Core` through `Squill.OracleBridge` | bridge process (the driver is not AOT compatible), .NET runtime required; run against `gvenzl/oracle-free:23-slim-faststart` in the tests |
| Informix | own P/Invoke layer over IBM's `clidriver` (`db2cli64.dll`, DRDA listener) | compatible: published WinUI exe connects, queries and cancels against `icr.io/informix/informix-developer-database` (Informix 15.0.1); the app ships `clidriver/` (about 125 MB, Windows x64 only, IBM licence in `clidriver/license`), see [docs/poc/informix-driver.md](docs/poc/informix-driver.md) |
| ClickHouse | `ClickHouse.Client` (HTTP, port 8123), read-only | compatible: published WinUI and Avalonia exes connect and query `clickhouse-server:26.11`; the driver is plain managed code, nothing to ship |
| SQL Server | `Microsoft.Data.SqlClient` | compatible (publish and startup only); the package raises IL2104/IL3053 itself |

TLS certificate files: the connection editor has an `Advanced TLS` section (under `Advanced`) with a CA file (PostgreSQL, MySQL, SQL Server), a client certificate and key (PostgreSQL, MySQL), the server name to check (PostgreSQL, SQL Server) and the key passphrase (PostgreSQL, kept in the OS secret store, never in the profile file).

Proxy: the `SSH` tab of the connection editor has a `Proxy` section (SOCKS5 or HTTP CONNECT, host, port, optional user and password kept in the OS secret store, never in the profile file); the proxy resolves the database host, and with an SSH tunnel it carries the SSH connection. Not available for SQLite; no system proxy or PAC detection.

Password source: the connection editor has a `Password source` box above the password: `Saved in the system keychain` (default), `Ask on connect` (a masked prompt at each connect; the password stays in memory for the session and is never written) or `From a command` (a command line run without a shell, for example `op read ...`, `vault kv get -field=password ...` or `pass show ...`; its output is the password, 10 s timeout). The first run of a new or changed command asks for confirmation showing the exact command line, and `Test command` runs it without showing its output. The command is stored in the profile file, the password never is.

Import from DBeaver: `Database > Import from DBeaver...` (or `Import from DBeaver` in the palette) reads a `.dbp` project export or a `data-sources.json`, shows one line per connection (engine, target, status; ones already present are unticked) and creates the ticked ones as SQuilL connections (PostgreSQL, MySQL / MariaDB, SQL Server, SQLite, Oracle, Informix). Passwords are never imported, and engines SQuilL does not support are listed as not importable.

SSH tunnels (`SSH.NET`) are compatible under the same conditions (publish and startup only). The jump host key is checked against `known-hosts.json` (`IKnownHostsStore`): the first key is shown with its fingerprint and remembered on your yes, a changed key is refused ([ADR 0013](docs/adr/0013-ssh-host-keys.md)).

Oracle runs through a separate bridge process that hosts the driver ([docs/poc/oracle-bridge.md](docs/poc/oracle-bridge.md)); the published app ships it in `oracle-bridge/` and needs the .NET runtime on the machine. Informix needs a DRDA listener on the server (port 9089 in the developer image) and runs on Windows x64 only for now; the IBM driver is redistributed under IBM's terms (`clidriver/license`). ClickHouse is read-only: connect over its HTTP port (8123 by default), browse the explorer, run `select` queries and read the results; every write path (grid editing, transactions, the table designer, imports, schema compare) refuses with a message. DB2, Snowflake and BigQuery are not supported; they are future candidates carded (not scheduled) in phase 21 of [the task index](docs/tasks/README.md). Phase 11 ran the four engines against real servers (Testcontainers). The feature-by-engine support matrix, what is not supported (Azure SQL, sequences, user-defined types, ...) and the manual window checks still pending are in [ADR 0008](docs/adr/0008-engine-parity.md). Tests and how to run them: [docs/testing.md](docs/testing.md).

SQL completion (phase 14): after `JOIN` the popup offers each table with its alias and the `ON` condition built from the foreign keys, inserts schema-qualified names where needed, follows the keyword-case setting, and has statement snippets (`sel`, `ins`, `upd`, `del`, `cte`, `crt`). Decisions and limits: [ADR 0011](docs/adr/0011-sql-completion.md).

Go to definition and find usages (query tab, both heads): `F12` (or `Ctrl+click`) moves the caret to the declaration of the alias, CTE or column under it, or selects the table in the explorer; `Ctrl+Shift+B` opens the table in the designer; `Shift+F12` or `Alt+F7` highlights every usage in the editor and lists them in a message result; `Esc` clears the highlights. The same actions are in the command palette.

Query parameters (both heads): `:name`, `@name` and `$name` are bound values, `${name}` is a text variable inserted as typed (not quoted; a value with `;` or a line break is refused). The panel under the editor asks the values before the run, shows a `text` badge on variables and a type hint (text, number, date, bool) on parameters that only checks the input; the last values are kept for the connection, shared by its tabs, until it is closed.

Rename a table or column (both heads): `Rename...` on a table or column in the explorer, `Shift+F6` in the query tab (name under the caret) or in the table designer (selected column). A dialog shows the DDL and, for each open query tab and saved snippet, the lines before and after; `Enter` in the name box only refreshes the preview, `Rename` applies it (production confirmation included) and the tabs are edited as one undo step.

Keyboard shortcuts (both heads): `Settings` > `Keyboard shortcuts` lists every action with its key (`Cmd` instead of `Ctrl` on macOS). Click a key and press the new one (`Esc` cancels); an action that shares its key with another one of the same view shows `Also used by: ...`, and `Reset` or `Reset all` restores the defaults. `Enter`, `Esc`, `Ctrl+C` and `Ctrl+V` cannot be assigned, and AltGr characters are never shortcuts. The overrides are stored in `keymap.json` in the data folder; menus, chips, tooltips and the command palette show the current keys.

Running a script (both heads): `Ctrl+Shift+Enter` or the `Script` button runs every statement and shows a `Script report` result with one row per statement (status, line, first line, rows, time; a click selects the statement in the editor, failed rows are red with the error and its position). The chevron of the button sets what happens after a failed statement for this tab: `Stop`, `Continue` or `Ask` (`Enter` in the question stops); the default is in `Settings`.

## Execution plan

`Expliquer` on the query toolbar opens a plan tab (`<name> · Plan`) for the statement under the caret with a tree, a graph and the raw text, relative cost, row estimates and, on SQL Server, the engine's own missing-index suggestion. `Expliquer` never runs the statement. `Analyser` runs it and shows real rows and timings, for read-only statements only (in a rolled-back transaction where the engine allows it); on a Production connection it asks first.

| Database | `Expliquer` | `Analyser` | Cost / estimate / timing |
|---|---|---|---|
| SQLite | yes (structure only) | no | none: nothing is invented |
| PostgreSQL | yes | yes, `BEGIN READ ONLY` then rollback | cost, estimate, timing, buffers |
| MySQL 8.x | yes | yes (`EXPLAIN ANALYZE`, no wrapper) | cost and estimate (estimated), timing (actual) |
| MariaDB 11.x | yes | yes (`ANALYZE FORMAT=JSON`, no wrapper) | cost and estimate (estimated), timing (actual) |
| SQL Server | yes (not with bound parameters) | yes, rolled-back transaction | cost, estimate, timing, missing index |

Oracle gives estimated plans (`EXPLAIN PLAN`) and actual plans (`V$SQL_PLAN_STATISTICS_ALL`, needs `SELECT_CATALOG_ROLE`); plan comparison and export do not exist. See [ADR 0010](docs/adr/0010-execution-plan.md) for the design and known limits; the screens still need the owner's checks of [docs/verification/plan.md](docs/verification/plan.md).

## Transactions and production confirmation

The query toolbar has an `Auto-commit | Manuel` toggle. In `Manuel` the first statement that writes opens a transaction (a `SELECT` never does); the toolbar then shows how many statements are not committed and `Valider` (`Ctrl+Alt+C`) / `Annuler` (`Ctrl+Alt+Z`), and the status bar shows how long it has been open. Closing the last tab, disconnecting, going back to auto-commit and quitting ask what to do with the open transaction. On a connection marked `Production`, every modifying statement, `Valider`, grid commit and designer apply asks first; a destructive statement (`DELETE` / `UPDATE` without `WHERE`, `TRUNCATE`, `DROP`) needs the database name typed, shows the planner's estimate of the rows it will touch, and `Entrée` cancels.

| Engine | Manual transactions | DDL inside a transaction | Rows estimate in the confirmation |
|---|---|---|---|
| SQLite | yes | transactional | no |
| PostgreSQL | yes (an error puts the transaction in the `Failed` state until `Annuler`) | transactional | yes |
| MySQL 8.x | yes | **commits implicitly**: the app asks first | yes |
| SQL Server | yes | transactional | yes |
| Oracle | yes | **commits implicitly**: the app asks first | no |

Oracle has manual transactions and commits implicitly on DDL. See [ADR 0012](docs/adr/0012-transactions-and-production-confirmation.md) for the design and known limits; the windows still need the owner's checks of [docs/verification/transactions.md](docs/verification/transactions.md).

## Auto-refresh of a query tab

The clock button before `Stop` re-runs the last run of a tab every `5 s`, `10 s`, `30 s`, `1 m`, `5 m` or a custom 1 to 3600 seconds (default `Disabled`, per tab, not saved). Only a read-only run that ended without error can refresh. A refresh writes no history, keeps the sort, filters, scroll and column widths, and does not close the completion popup. It pauses while grid edits are pending, a value is being edited, the transaction failed, the session is busy or the tab is hidden, and it stops on the first failed refresh or on `Stop`.

## AI assistant (optional)

Off by default: while the assistant is off in `Settings > AI assistant`, nothing is ever sent. The page opens with a status line and `Turn on`: choose a provider from the presets (OpenAI, Anthropic, Mistral, Ollama, LM Studio or `Custom`, which keeps the base URL you type), type a model name and, for a remote provider, an API key (kept in the system secret store, never in `settings.json`; a server on this machine needs none, so the key row is hidden for a local address). `Turn on` first shows what will be sent and what never is, and turns the assistant on only when you accept; `Turn off` keeps the provider, model and key.

Through an AI CLI: instead of an API key you can choose `Claude Code (CLI)`, `Codex (CLI)`, `Gemini CLI` or a custom command in the same provider list. SQuilL looks the program up on `PATH` (`Detect`) or takes the full path you type, and the CLI keeps its own sign-in: SQuilL stores no key for it. The request (the very text the preview shows, with the exact command line) is written to the program's standard input, never on its command line; SQuilL runs it without a shell, in an empty temporary folder, with a time limit (default 120 s, 10 to 600), and `Stop` kills it. The CLI is a third-party program that sends the text to its own service under its own terms and retention policy, which the settings page and the consent say. Claude Code's preset turns its tools off; the Codex and Gemini presets cannot fully do so (Codex runs read-only) and the page warns about it. Changing the command or its arguments turns the assistant off until you turn it on again with the consent. The Codex and Gemini presets are defaults you can edit, not verified against those programs.

The assistant is a panel docked on the right of a query tab: the sparkle button of the toolbar or `Ctrl+Shift+I` opens it (the gear and `Set up...` open the settings on the AI page, as does `AI assistant settings...` in the command palette). Each tab has its own conversation, with the quick actions `Generate` (describe a query, `Ctrl+Enter` sends), `Explain` (the selected statement or the whole text) and `Fix error` (the last failed statement; `Fix with AI` appears under a failed result). Every request first opens `Review what will be sent`: the warning for a Production connection, the host and model, one expander per part (your text, the system prompt, the schema, the statement...), the size and an estimate of the tokens; nothing leaves the machine until you press `Send` (`Enter` and `Esc` cancel). The reply shows SQL blocks with `Insert`, `Replace selection` and `Copy`; after a fix, the proposal card has `Review...`, which opens the failed and the proposed statement side by side with the diff and `Apply fix` (the assistant never runs a statement). What is sent: your prompt, the dialect, the statement, and the structure (names, types, keys) of the tables the statement references, their foreign key neighbours and then other tables up to the `Tables in the context` limit (default 50). Not sent: connection names, hosts, users, file paths, and no data rows, unless `Allow sample rows` is on in the settings and you tick `Include sample rows (5)` for one request (the first rows of the current result then appear in the preview). On a Production connection the string literals of the statement are replaced and the preview carries a warning line. The `Test` button on the settings page sends one word after its own preview. The decisions are in [ADR 0019](docs/adr/0019-ai-assistant.md), [ADR 0020](docs/adr/0020-ai-assistant-through-a-cli.md) and the privacy summary is in [docs/release.md](docs/release.md#ai-assistant-privacy).

## Dropping several tables, and what phase 20 did not verify

In the explorer, select several tables (Ctrl+click, Shift+click) and use `Supprimer N tables` or `Delete`: the confirmation lists them, referencing tables go first, a table outside the selection that references one blocks the drop (there is no `CASCADE`), and PostgreSQL, SQL Server and SQLite drop all or none (MySQL stops at the first failure). Dropping a single table now follows the same path, including the Production confirmation. Checklist for the owner: [docs/verification/multi-delete.md](docs/verification/multi-delete.md).

Phase 20 drove the windows with `tools/visual/Drive-Window.ps1`, but most passes are partial: English and the light theme are mostly not driven, the WinUI import wizard was seen only on its first step, the Avalonia multi-select was never driven in the published app, and nothing ran on Linux or macOS. The WinUI and Avalonia AOT publishes show only the four known third-party warnings. The full list is in [the task index](docs/tasks/README.md) ("Left open by phase 20") and [ADR 0017](docs/adr/0017-verification-and-multi-delete.md).

## Schema designer and ER diagram

Open a table in the designer to create or alter columns, indexes and foreign keys: the generated DDL is previewed before it runs. The ER diagram shows the tables of a schema with their foreign keys, can be exported to SVG, and remembers box positions per connection. Both work on SQLite, PostgreSQL, MySQL / MariaDB and SQL Server.

- SQLite changes that `ALTER TABLE` cannot express are done by rebuilding the table inside a transaction (foreign keys are checked afterwards).
- MySQL / MariaDB does not roll back DDL: if a statement fails, the earlier ones stay applied, and the designer warns about it.

See [ADR 0004](docs/adr/0004-schema-designer.md) for the design and what is not covered.

## Editing data

Results of a plain `SELECT` over one table can be edited in the grid: change cells, add rows, delete rows, then commit or discard. The primary key must be selected; otherwise the result is read-only and the panel says why (join, view, `DISTINCT` / `GROUP BY` / `WITH`, no primary key, key column not selected). The generated `INSERT`, `UPDATE` and `DELETE` statements can be previewed before they run, and all changes are applied in one transaction (MySQL / MariaDB engines without transactions excepted).

- **Result header.** Two rows above the grid (both heads): the view row (result tabs with their row count, `Grid | Chart`, search, `Export`) and the edit row (editable or read-only with its reason, labelled `Add row`, `Delete` and `Revert` buttons, the pending changes count). On a narrow window the labels fold to icons in a fixed order, then `Export`, `Delete` and `Revert` move into a `...` menu; no label ever wraps onto a second line.
- The cell editor follows the column type, with true / false / NULL and date pickers and a `DEFAULT` choice; a long or JSON value opens a preview pane on the right. The explorer shows only what you choose: a DataGrip-style popup, opened from the `n of m` badge on connection, database and schema rows, checks databases, schemas and tables and accepts wildcard patterns (saved per connection through `ITableFilterStore`).
- A binary value (`BLOB`, `bytea`, `varbinary`) in the preview pane opens as a hex dump, or as the picture itself when it is a PNG, JPEG, GIF, BMP or WebP (`Hex | Image` switch, `1:1` for the real size, a picture that cannot be decoded falls back to the dump). `Save to file...` writes the bytes to a file, and `Load from file...` replaces the cell value from a file (edit rules and the 100 MB limit apply).
- **Charts.** The `Grid | Chart` switch in the result header (both heads) turns the loaded rows of a result into a bar, line, area, scatter or pie chart: pick the X column, tick one or more numeric Y columns and an aggregation (sum, count, average, minimum, maximum), hover a mark for its value, and use `Export SVG` or `Export CSV`. Very large results are thinned to keep the chart fast, and a notice says so. Settings are kept in memory for the open result only.
- **Column statistics.** The `Statistics` section of the column menu (both heads) shows rows, nulls, distinct values, min, max, mean, median, standard deviation or the text length range, and a histogram, always "over N loaded rows"; `Compute on server` runs one read-only aggregate query (count, distinct, min, max, average) on the source table when the result comes from a single table.
- A GeoJSON or WKT value in the preview pane can be drawn with the `Map` switch (both heads): polygons with holes, lines and points on a pannable canvas (wheel zoom, drag, `Fit`), a scale bar when the coordinates are longitude / latitude, and a click on an item lists its properties. `View as map` in a column menu draws every loaded value of the column over the grid. A PostGIS `geometry` column is not readable as such: select `ST_AsGeoJSON(column)`.
- A JSON value in the preview pane opens as a tree (`Text | Tree` switch, both heads): keys and values coloured by kind, 500 children at a time with a `Show 500 more` row, a search over keys and values of the whole document (`Enter` / `Shift+Enter` for the next / previous match, capped at 1,000), `Right` / `Left` / `Enter` to open and close nodes and a right-click menu to copy a value, its path (`$.features[3].id`) or the subtree as JSON. A value above 50 MB stays in the text view. The `Text` side shows the JSON in the code editor: colours, line numbers, folding of objects and arrays, `Ctrl+F` and a `Wrap lines` switch; it can be edited and applied when the cell can be. A JSON text over 1,000,000 characters stays in the plain text view.
- Updates and deletes match the primary key only: if someone else changed other columns of the row meanwhile, your commit overwrites them (last write wins). A row deleted by someone else makes the commit fail and roll back.
- Right-click in the grid for `Copy` (tab-separated) and `Copy as`: CSV, JSON, Markdown, SQL `INSERT` / `UPDATE` / `DELETE` (the last two need a result from one table with a primary key) and a SQL `IN` list; `Ctrl+Shift+C` repeats the last format. In the explorer, `Script as` on a table gives `CREATE TABLE`, `SELECT`, `INSERT`, `UPDATE` and `DELETE` templates in a new query tab.
- A column that is a foreign key shows a key glyph in its header. A cell whose key can be followed shows a small arrow at its right edge on the hovered row and on the active cell: click it to open the referenced row (a short menu when the column belongs to several keys); `Ctrl+B` does the same from the keyboard. The same action, or `Go to referenced row` in the right-click menu, opens the row it points to in a new query tab; `Referencing rows` lists the rows of other tables that point to the row. Both need a result from one table, and a `NULL` key cannot be followed.
- The DML tests for PostgreSQL, MySQL / MariaDB and SQL Server need Docker and have never been run, and the edit flow was not driven by hand in either head.

See [ADR 0005](docs/adr/0005-grid-editing.md) for the design and what is not covered.

## Script files

`Ctrl+O` opens a `.sql` file in a query tab on the active connection; `Ctrl+S` saves it (a scratch tab asks for a path), `Ctrl+Shift+S` saves under another name. The tab is named after the file and shows a dot while it holds unsaved changes. Files are read with byte order mark detection (UTF-8 by default) and written as UTF-8 without a mark, keeping the file's line endings. A file changed on disk reloads silently while the tab is clean; with unsaved edits a banner offers `Reload` or `Keep mine`. Closing the tab or the application asks `Save`, `Don't save` or `Cancel`. The File menu lists the last 20 files (`recent-files.json` in the data folder).

The `Files` panel on the left rail lists script folders you add (`Documents/SQuilL scripts` the first time), with favorites on top, a filter box and a context menu: open, new file or folder, rename, delete (to the recycle bin), reveal, add to favorites. `F11` toggles a bookmark on the caret line (a tint and a bar in the gutter), `Shift+F11` lists the bookmarks; bookmarks of a file tab are kept in `bookmarks.json`.

Local history: each save of a file tab, and every 5 minutes each tab with unsaved changes or a scratch tab with text, keeps a version under `local-history/` in the data folder (same text kept once, 30 days, at most 200 MB). The palette action `Local history...` lists the versions (time, size, first line that differs from the current text); choosing one opens a diff tab with a `Restore this version` button, which replaces the editor text (the text it replaces is kept as a version first). Scratch tabs are not reopened at startup.

The right `Properties` panel (columns and indexes of the selected table or view) can be closed with the button in its header or `Ctrl+Alt+P` (both heads): it folds into a narrow rail on the right edge, and the table button of that rail opens it again. The choice is kept between runs.

When a script folder is inside a Git working tree and `git` is on `PATH`, rows show a status letter (`M` modified, `A` added, `D` deleted, `?` untracked), `Compare with HEAD` opens a read-only diff tab (lines start with `-`, `+` or a space) and `Commit...` opens a dialog with the changed files and a message (`Ctrl+Enter` commits). Nothing else of Git is built; your Git configuration, signing and hooks apply.

## Backup and restore

Right-click a database, a schema or a table in the explorer: `Export DDL...` writes the `CREATE` statements, `Dump...` adds the data (generated SQL, always available, portable within one engine) or uses the engine's own tool (`pg_dump`, `mysqldump`) when it is on `PATH`; SQLite copies the file with `VACUUM INTO`, SQL Server runs `BACKUP DATABASE` (the file is on the server). `Restore...` opens a SQL file in a query tab (the script runner and the production confirmation apply) or runs `pg_restore`, `psql`, `mysql` or `RESTORE DATABASE`. The password goes to the tool through its environment only.

Right-click a table in the explorer and choose `Generate test data...`: set the number of rows (up to 1,000,000) and a seed, pick a generator per column (automatic from the type and the name: names, e-mails, cities, dates, numbers in range, UUIDs, JSON...), the share of NULLs, see the first 10 rows, then `Generate`. Rows go through the import runner (batches, one transaction, rejected rows, production confirmation); identity and generated columns are skipped and foreign keys reuse existing parent keys.

## Home, compare, sessions, privileges and import

A home page with the recent connections, a structure compare of two databases of the same dialect, or of a SQLite or MySQL source with a PostgreSQL target (a type mapping review, equivalent columns shown as such, a PostgreSQL migration script), with an editable migration script, a data compare of one table between two connections (differing rows side by side, a sync script you can save or run on the target), a sessions and locks monitor (PostgreSQL, MySQL, SQL Server), a roles and privileges matrix (PostgreSQL, MySQL, SQL Server) with a user and role editor (create, alter and drop users and roles, passwords, memberships; every change is a script you review first) and a CSV import wizard into an existing table. Every write goes through the statement runner and the production confirmation. Decisions, limits and what is not built: [ADR 0015](docs/adr/0015-remaining-mockups.md); owner checklist: [docs/verification/new-screens.md](docs/verification/new-screens.md).

## Build and test

The version is written once, in [eng/Version.props](eng/Version.props) (`SquillVersion`); the release tag is `v` + that value.
`pwsh eng/get-version.ps1 [-Tag v0.1.0]` prints it and checks a tag against it.

Prerequisite: the .NET SDK pinned in [global.json](global.json) (11.0.100).

```bash
dotnet build Squill.slnx -c Release -warnaserror
dotnet test --solution Squill.slnx -c Release
```

`Squill.slnx` builds everywhere (Windows, Linux, macOS). `Squill.Windows.slnx` adds the WinUI 3 head and its tests and only builds on Windows:

```bash
dotnet build Squill.Windows.slnx -c Release -warnaserror
```

Tests that need Docker (PostgreSQL, MySQL, SQL Server containers through Testcontainers) are skipped unless `SQUILL_DOCKER_TESTS=1` is set:

```bash
SQUILL_DOCKER_TESTS=1 dotnet test --solution Squill.slnx -c Release
```

On PowerShell use `$env:SQUILL_DOCKER_TESTS = '1'` before the command. With Podman and no Docker, `pwsh eng/run-docker-tests.ps1` does it all; see [docs/testing.md](docs/testing.md).

Native AOT publish of a head (zero IL2xxx/IL3xxx warnings expected):

```bash
dotnet publish src/Squill.App.WinUI -c Release -r win-x64
dotnet publish src/Squill.App.Avalonia -c Release -r win-x64
```

Run a head from its publish folder (`-o`), not from `bin/.../native/`: that folder holds the raw compiler output without the Windows App SDK DLLs and `.pri` files, so the exe fails at startup with `DllNotFoundException: Microsoft.WindowsAppRuntime.dll`.

```bash
dotnet publish src/Squill.App.WinUI -c Release -r win-x64 -o artifacts/winui
artifacts/winui/Squill.App.WinUI.exe
```

Design tokens (`tokens/squill.tokens.json`) are turned into XAML/AXAML by `tools/Squill.TokenGen`:

```bash
dotnet run --project tools/Squill.TokenGen -c Release -- tokens/squill.tokens.json <output folder>
```

### Windows package

`eng/pack-windows.ps1` is the release build entry point: it publishes the WinUI head with Native AOT and packs it with Velopack (`dotnet tool restore` installs `vpk`) into `artifacts/releases`. The version comes from `eng/Version.props`, the notes from the matching section of `CHANGELOG.md` (a local pack of the current version needs that section), the channel from the version (`stable-x64`, or `beta-x64` for a `-beta.N` version; `-AlsoBeta` packs a stable version for both).

```powershell
./eng/pack-windows.ps1                       # version of eng/Version.props
./eng/pack-windows.ps1 -Version 0.0.1-test -AllowVersionOverride   # local check, Unreleased notes
./eng/pack-windows.ps1 -FromGithub -AlsoBeta # also downloads the previous release so vpk builds deltas
```

The `release` GitHub workflow (`.github/workflows/release.yml`) runs the same script.

### LoomTerminal

Both heads get their terminal tabs from the [`LoomTerminal.WinUI`](https://www.nuget.org/packages/LoomTerminal.WinUI) and [`LoomTerminal.Avalonia`](https://www.nuget.org/packages/LoomTerminal.Avalonia) NuGet packages (see [ADR 0002](docs/adr/0002-editor-and-terminal-components.md)); nothing to configure. The WinUI head targets `net11.0-windows10.0.26100.0`.

## Project layout

Dependency graph: `Core` <- `Data` <- `Data.<Driver>`; `Core` <- `Sql`; `Core` <- `Platform`; `Presentation` -> Core, Data, Sql, Platform; heads -> Presentation + providers.

| Project | Role |
|---|---|
| `src/Squill.Core` | Dialects, connection profile, result and schema models |
| `src/Squill.Data` | Provider contracts (`IDatabaseProvider`, connections, result readers, optional `IPlanReader`) and registry |
| `src/Squill.Data.Sqlite`, `.Postgres`, `.MySql`, `.SqlServer` | One provider per database (execute, stream, read schema) |
| `src/Squill.Sql` | Per-dialect tokenizers, hand-written parser, completion, diagnostics, hover, signature help, formatter, highlighter |
| `src/Squill.Platform` | Secret stores (DPAPI, libsecret, Keychain), app paths, profile/history/snippet/settings/table-filter stores, single-instance guard (`SingleInstance`), SSH tunnel and known-hosts store |
| `src/Squill.Presentation` | UI-framework-free view-models, composition root, terminal launcher |
| `src/Squill.App.Shared` | Source shared (linked) by both heads, such as the LoomTerminal host |
| `src/Squill.App.WinUI` | WinUI 3 head (Windows, Win2D grid) |
| `src/Squill.App.Avalonia` | Avalonia head (macOS, Linux, Windows) |
| `src/Squill.DesignSystem` | Design token model and XAML/AXAML generator |
| `tools/Squill.TokenGen` | Command-line wrapper around the token generator |
| `tools/Squill.GrammarGen` | Generates the TextMate grammars in `assets/grammars/` |
| `tools/Squill.AotProbe.*` | One Native AOT console per driver (SQLite, Postgres, MySQL, SQL Server, SSH.NET) |
| `tools/Squill.Bench` | BenchmarkDotNet tokenizer benchmarks |
| `tests/*.Tests` | One xunit.v3 test project per source project |

## Documentation

- [Architecture note and risks](docs/architecture.md)
- [Testing](docs/testing.md), [column types per engine](docs/column-types.md), [verification reports](docs/verification/sqlite.md)
- ADRs: [0001 target framework](docs/adr/0001-target-framework.md), [0002 editor and terminal components](docs/adr/0002-editor-and-terminal-components.md), [0003 SQL parser](docs/adr/0003-sql-parser.md), [0004 schema designer](docs/adr/0004-schema-designer.md), [0005 grid editing](docs/adr/0005-grid-editing.md), [0006 visual conformance](docs/adr/0006-visual-conformance.md), [0007 localization](docs/adr/0007-localization.md), [0008 engine parity](docs/adr/0008-engine-parity.md), [0009 release and auto-update](docs/adr/0009-release-and-auto-update.md), [0010 execution plan](docs/adr/0010-execution-plan.md), [0011 SQL completion](docs/adr/0011-sql-completion.md), [0012 transactions and production confirmation](docs/adr/0012-transactions-and-production-confirmation.md), [0014 grid filter and command palette](docs/adr/0014-grid-filter-and-command-palette.md), [0015 remaining mockups](docs/adr/0015-remaining-mockups.md)
- Proofs of concept: [AOT drivers](docs/poc/aot-drivers.md), [grid](docs/poc/grid.md), [editor](docs/poc/editor.md)
- [Task cards](docs/tasks/README.md)

## License

[MIT](LICENSE)
