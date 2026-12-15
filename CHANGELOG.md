<!-- Release notes live here and nowhere else; eng/release-notes.ps1 extracts one section for the GitHub Release and the app. -->
<!-- Format: "## [Unreleased]", then "## [<SemVer>] - <yyyy-MM-dd>" with "### Added|Changed|Fixed|Removed" and "-" bullets. -->
<!-- Allowed markdown: ### headings, - bullets, paragraphs, **bold**, `code`, [text](https://...). No tables, images, HTML or nested lists. -->

# Changelog

## [Unreleased]

### Added

- AI assistant: use a locally installed AI CLI (Claude Code, Codex, Gemini CLI or a custom command) instead of an API key; the previewed text goes to its standard input and the CLI keeps its own sign-in.
- Cell preview: the Text view of a JSON value uses the code editor, with JSON colours, line numbers, folding, find and a Wrap lines switch (both heads).

### Changed

- Settings: the Keymap, AI assistant and Advanced sections have their own icons (keyboard, sparkle, sliders) instead of the same sun icon.
- AI assistant, both heads: the assistant is a panel docked on the right of a query tab (sparkle button or `Ctrl+Shift+I`) with one conversation per tab, context chips and quick actions; `Review what will be sent` shows the request in one expander per part, a fix is reviewed in its own dialog with the diff before `Apply fix`, and `Settings > AI assistant` has a status line with `Turn on` (with a consent that says what is sent) and `Turn off`, provider presets, and no key field for a local server. The privacy rules are unchanged: nothing is sent without the preview and `Send`.

## [0.6.0] - 2026-12-14

### Added

- ClickHouse is a supported engine, read-only: its own tile and icon in the connection editor (default port 8123), explorer, query tabs with ClickHouse highlighting and completion; grid editing, transactions and the table designer are refused with a message.
- Cross-engine schema compare now also accepts a MySQL or MariaDB source with a PostgreSQL target (same type mapping review, equivalent rows and PostgreSQL migration script).
- Import connections from DBeaver, both heads: `Database > Import from DBeaver...` reads a `.dbp` export or a `data-sources.json`, previews each connection with its engine and target, and creates the ticked ones. Saved passwords are never imported; unsupported engines are listed as not importable.
- AI assistant, both heads: an `Include sample rows (5)` check box (shown only when `Allow sample rows` is on in the settings) adds the first rows of the current result to one request, visible in the preview, and a fix reply shows the failed and the proposed statement in two linked diff panes.
- AI assistant (optional, off by default), both heads: a panel under the editor to generate SQL, explain a statement and fix a failed one with an OpenAI-compatible or Anthropic provider (a local Ollama or LM Studio works too). Every request is shown in full and sent only when you press `Send`; table structure only, no rows; the API key stays in the system secret store. See `Settings > AI assistant`.
- Grid, both heads: a small arrow button inside foreign key cells opens the referenced row (a menu when the column belongs to several keys); `Ctrl+B` does the same.
- `Help > Report an issue...` in both heads: shows the exact text (app version, head, OS, language; nothing else) and opens the GitHub new-issue page with it after you confirm.
- Local history of scripts, in both heads: saves and a 5-minute snapshot of unsaved or scratch tabs are kept on disk (30 days, 200 MB); `Local history...` in the palette lists the versions, opens a diff against the current text and `Restore this version` puts it back.
- Collapsible properties panel, in both heads: a close button in the header of the right panel (or `Ctrl+Alt+P`, `Show or hide the properties panel` in the palette) folds it to a narrow right rail whose table button opens it again; the choice is kept in the settings.
- Custom themes, in both heads: Settings, Appearance has a `Custom theme` list (presets and the JSON files of the themes folder) that overrides colour tokens over the light or dark theme without a restart, with colour chips, `Import...`, `Open themes folder`, and a note for import errors or low text contrast.
- Keyboard shortcuts you can change, in both heads: Settings has a `Keyboard shortcuts` page listing every action with its key; click a key, press the new one (`Esc` cancels), see a warning when another action of the same view already uses it, and reset one or all. `Enter`, `Esc`, `Ctrl+C` and `Ctrl+V` are reserved. Menus, chips, tooltips and the command palette show the current keys.
- Users and roles in the security tab, in both heads: the privilege matrix now also reads MySQL and SQL Server, and `New user`, `New role`, `Edit` and `Drop` open an editor (login, masked password typed twice, engine options, member lists) that adds `CREATE` / `ALTER` / `DROP` statements to the script you review before applying.
- Test data generator, in both heads: `Generate test data...` on a table opens a window with the row count, a seed, a generator and a NULL share per column and a 10-row preview, then fills the table through the import runner (identity and generated columns skipped, foreign keys drawn from existing parent rows).
- Column statistics, in both heads: a `Statistics` section in the column menu shows rows, nulls, distinct values, min, max, mean, median, deviation or text length range and a histogram over the loaded rows, and `Compute on server` runs one read-only aggregate query on the source table when the result comes from one table.
- Charts of a result, in both heads: a `Grid | Chart` switch in the result header draws bars, lines, areas, scatter or a pie from the loaded rows (X column, one or more numeric Y columns, optional aggregation, legend, hover tooltip) and exports the chart as SVG or its data as CSV.
- GeoJSON and WKT values in the cell preview pane, in both heads: a `Map` switch draws the shapes (polygons with holes, lines, points, a scale bar for longitude / latitude data) with wheel zoom, drag to pan, `Fit` and a click to list the properties of an item; `View as map` in the column menu draws every loaded value of a column; very large collections are thinned to 100,000 points.
- Binary values in the cell preview pane, in both heads: a `Hex | Image` switch, a virtualized hex dump (offset, bytes, ASCII, 4,096 rows per page) and, for a PNG, JPEG, GIF, BMP or WebP picture, the image fitted to the pane or at `1:1`, plus `Save to file...` and `Load from file...`; a picture that cannot be decoded falls back to the hex dump and says so.
- JSON tree in the cell preview pane, in both heads: a lazy, searchable tree over the whole value (500 children at a time, search with next / previous match, copy value, path or subtree as JSON) next to the existing text view, with a `Text | Tree` switch; values above 50 MB stay as text.
- Backup and restore, in both heads: `Export DDL...`, `Dump...` and `Restore...` in the explorer (generated SQL, `VACUUM INTO` on SQLite, or the engine tool `pg_dump` / `mysqldump` when found), with a progress log and `Cancel`; a SQL file restores through the script runner and the production confirmation.
- Data compare, in both heads: compare one table between two connections (`Compare data` in the palette), see the changed, only-in-source and only-in-target rows side by side, filter them with the summary chips, and generate a sync script to save as `.sql` or run on the target (with the production confirmation).
- Files panel on the left rail, in both heads: script folders with favorites, a filter and a context menu (open, new, rename, delete to the recycle bin, reveal), and `F11` / `Shift+F11` editor line bookmarks drawn in the gutter.
- `Copy as` in the grid context menu (CSV, JSON, Markdown, SQL `INSERT` / `UPDATE` / `DELETE`, SQL `IN` list; `Ctrl+Shift+C` repeats the last format) and `Script as` `SELECT` / `INSERT` / `UPDATE` / `DELETE` templates on explorer tables, in both heads.
- Git for script folders, in both heads: status letters on Files panel rows, `Compare with HEAD` in a read-only diff tab and a `Commit...` dialog (needs `git` on `PATH`).
- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Cross-engine schema compare, in both heads: pick a SQLite source and a PostgreSQL target in the schema compare tab, review the type mapping of lossy columns (accept or choose another type), see equal and equivalent objects muted next to the differences, and get a PostgreSQL migration script; other engine pairs are refused with a message.
- Script report: running a whole script shows one row per statement (status, line, rows, time, error with its position; a click selects the statement), and the `Script` button menu chooses `Stop`, `Continue` or `Ask` after a failed statement, with a default in the settings, in both heads.
- `${name}` text variables in queries (a table name, a schema, a list) are asked in the parameters panel and inserted as typed, a value with `;` or a line break is refused; parameter values are remembered per connection across tabs, and a row can carry a type hint (text, number, date, bool) that checks the input.
- Rename a table or column with a preview, in both heads: `Rename...` in the explorer, `Shift+F6` in the query tab and the table designer; the dialog lists the DDL and the edited lines of the open query tabs and snippets before anything is changed.
- Go to definition and find usages in the query tab, in both heads: `F12` / `Ctrl+click` (declaration, or the table in the explorer), `Ctrl+Shift+B` (table designer), `Shift+F12` / `Alt+F7` (usages highlighted and listed), `Esc` clears the highlights.
- Password source in the connection editor: saved in the system keychain, asked at each connect (masked prompt, kept in memory only) or read from an external command (confirmation showing the exact command line, `Test command`), in both heads.
- Proxy in the connection editor (`SSH` tab > `Proxy`): SOCKS5 or HTTP CONNECT with host, port, user and password (stored in the OS secret store), used by the connection test, by sessions and by the SSH tunnel.
- TLS certificate files in the connection editor (`Advanced` > `Advanced TLS`): CA file, client certificate and key with `Browse...` buttons, server name and key passphrase (stored in the OS secret store), enabled per engine.
- Informix is a supported engine (Windows x64): connect over the DRDA listener, explorer from the system catalogue, queries, grid, cancel and transactions, through IBM's `clidriver`, which the app ships in `clidriver/` with its licence text (`clidriver/license`). Grid editing, the designer, plans and the terminal are not done yet.
- Oracle is a supported engine through a bridge process (the .NET runtime is required): several result sets, manual transactions, cancel, grid editing with generated keys, table designer, execution plans, `sqlplus` terminal and TCPS, verified end to end on an Oracle Free container.
- MariaDB: `Explain` and `Analyze` show the execution plan (`EXPLAIN FORMAT=JSON` and `ANALYZE FORMAT=JSON`), the manual transaction state is read from the server, and MariaDB 11.4 joins the support matrix of the engine-parity record.
- Explorer filter popup, opened from an `n of m` badge on connection, database and schema rows or from the context menu: choose which databases, schemas and tables are shown, with wildcard patterns. It replaces the "Tables to show" dialog, is saved per connection, and filters saved by earlier versions are kept.
- Auto-refresh of a query tab: a clock menu before `Stop` re-runs the last read-only query every 5 s, 10 s, 30 s, 1 m, 5 m or a custom interval; it keeps the sort, filters, scroll and column widths, pauses on pending edits and stops on error.

### Changed

- Result header, in both heads: two rows (view, then edit) with labelled edit buttons, the row count and the pending changes; on a narrow window labels fold to icons in a fixed order and never wrap.

### Fixed

- A MySQL / MariaDB schema dump no longer qualifies view bodies with the source database, so a restored view reads the tables of the database it was restored into.
- Saving a connection on a fresh install no longer crashes (deleting a secret when the secrets folder did not exist yet threw an unhandled error).
- Following a foreign key on PostgreSQL no longer fails with `operator does not exist: integer = text`: the followed value is bound with its column type.
- WinUI: opening the parameters panel (any query with `@name`, `:name` or `${name}`) no longer crashes the app; typed hints (number, date, boolean) now bind typed values.
- WinUI: the first query tab's editor no longer stops accepting typed text after another tab is added.
- MySQL / MariaDB schema dumps now restore into the connected database (names of the dumped database are no longer qualified); dumps made before still point at the source database.
- Avalonia explorer context menu showed every entry for every node and its clicks found no node (the menu did not get the node as data context before opening).
- Foreign keys in the grid, in both heads: a key glyph on foreign key column headers, `Go to referenced row` (`Ctrl+B`) and `Referencing rows` in the cell context menu, each opening the matching rows in a new query tab.
- WinUI Git commit dialog colours were not repainted on a theme change.
- Connecting to Informix no longer crashes the WinUI window on a machine whose locale uses a decimal comma: IBM's driver switched the whole process to the user locale while connecting, and the native tab control then failed to parse its own geometry. The "C" locale is restored right after the connect.
- Pasting a very long text (100,000 characters or more) into a result grid, a cell editor or the value pane shows a `Pasting…` popup with a progress bar instead of freezing the window with no sign of life.

## [0.5.2] - 2026-11-20

### Fixed

- Updates: the choice At start and every hour now checks at every start, not only when the last check is more than 55 minutes old, so a release published a few minutes after the previous check is offered at the next launch.

## [0.5.1] - 2026-11-20

### Fixed

- WinUI explorer: clicking a database, schema or folder node highlights only that row instead of every expanded row below it.

## [0.5.0] - 2026-11-20

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Explorer: select several tables (Ctrl+click, Shift+click) and drop them in one action from the context menu or with `Delete`. The confirmation lists the tables, referencing tables are dropped first, a table outside the selection that still references one blocks the drop, and PostgreSQL, SQL Server and SQLite drop them all or none (MySQL stops at the first failure and says what was dropped).

### Fixed

- Dropping a table on a Production connection now asks the production confirmation and runs inside the open manual transaction (it used to run without either); MySQL asks about the implicit commit first.
- WinUI: the light theme now also applies to the command palette, the grid filter bar, the search boxes, the history status colors, the plan details panel and the splitters, even when Windows is dark.
- WinUI: the schema compare script pane redraws when its text changes; the privilege matrix shows its seven columns at 1440 px; the read-only marker under a filter, the export menu count and the CSV separator label are correct.
- WinUI and Avalonia: a completion popup with a single entry no longer stays open after `Ctrl+Enter` runs the query.
- Avalonia: the compare status bar shows the target environment after the sides are swapped; the privileges and sessions tabs no longer show the query view through them; `Annuler` stays visible in the toolbar with a transaction open at 1440 px.
- Home page: an Oracle connection card now has its engine badge and name, and a click on any card says "Connecting..." until the connection is open instead of looking unresponsive.
- WinUI explorer: names are no longer cut at the bottom, so leading underscores (`__EFMigrationsHistory`) and the tails of g, y and p show again.
- WinUI: the SQL editor now follows the light theme instead of staying dark.

## [0.4.1] - 2026-11-19

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Settings > Updates: a new choice, At start and every hour, checks for a new version at start (without delaying it) and then every hour while SQuilL stays open. The daily and weekly choices now also check while the app stays open.

## [0.4.0] - 2026-11-18

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Home page: when no tab is open and no connection is active, the main area shows the recent connections (`Ctrl+1` to `Ctrl+6`), quick actions, a tip and a search box that opens the command palette. A setting decides whether it shows at startup.
- Schema compare: compare the structure of two connected databases of the same dialect, see the differences side by side, and get an editable migration script to copy, save, open in the editor or run on the target (with the production confirmation).
- Sessions and locks: a monitor for PostgreSQL, MySQL and SQL Server with the sessions table, who blocks whom, cancel query and end session. It refreshes only while its tab is active.
- Roles and privileges (PostgreSQL): a matrix of the privileges of a role on tables and views, the generated `GRANT` and `REVOKE` statements, and Apply.
- Import: a CSV file wizard into an existing table, with a preview, column mapping and conversions, an error policy, a file of rejected rows and progress.
- Menu items, palette actions and explorer context items for each of these features, disabled with a reason when the connection or the engine does not support them.
- Grid: a filter bar with typed filters (equals, contains, greater than, is null, in a list, ...), a search box (`Ctrl+F`) and a column menu with sort and a filter by value. Filtering works on the loaded rows, makes the grid read-only until it is cleared, and does not change what Export writes.
- Command palette on `Ctrl+K` (or a click on the title bar search box): actions, tables and routines of every open connection, query history and go to line, with the matching letters highlighted. A history entry is inserted into the editor and never run.
- SSH tunnels check the host key of the jump host: the first key is shown with its fingerprint and remembered only if you trust it, and a changed key is refused with both fingerprints and the file to edit if the server was reinstalled.
- Table designer: a warning when a SQLite trigger uses a column that is renamed or dropped.

### Changed

- The query parameters prompt is now a panel under the editor instead of a dialog.
- WinUI explorer: row height and environment pills match the mockup.

### Fixed

- Names that are SQL keywords (a role or table called `user`, for example) are quoted in completion and in generated `GRANT` scripts.
- The sessions list and the privilege matrix say how many rows are not shown when there are more than 400.
- Home page: each recent connection shows its details line and open-tab count, and the new connection card has its subtitle. The Avalonia tip text wraps inside its card.
- WinUI privileges: the seven privilege columns fit at 1440 px, the legend is no longer cut off, and a role with one member reads in the singular. The sessions table columns are narrower so the wait and query columns are visible.
- WinUI: with the light theme chosen and a dark system theme, the editor, filter bar, plan table and splitters now follow the chosen theme; confirmation dialogs use the app theme; the production confirmation dialog has its danger frame and highlighted keywords.
- Schema compare: the Added, Modified and Removed filter chips scroll sideways instead of being cut off in the narrow list pane.
- Avalonia: the command palette footer hints no longer run into the result count.
- Typing in a long script is no longer slowed down by the SQL diagnostics, which now run in the background.
- The formatter keeps `TOP` and `WITH TIES` with their `SELECT`.
- A custom delimiter glued to the statement, such as `END$$`, now splits the script correctly.

## [0.3.0] - 2026-11-13

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Transactions: an Auto-commit / Manual toggle, a pending-changes pill, Commit and Rollback (`Ctrl+Alt+C`, `Ctrl+Alt+Z`) and a status bar segment, on SQLite, PostgreSQL, MySQL / MariaDB and SQL Server. Grid commits and designer applies run inside your open transaction, and closing, disconnecting or quitting asks what to do with it.
- Production confirmation: statements that modify data or schema on a Production connection ask first, with the estimated number of rows touched, and the same applies to Commit, grid commits and designer applies.
- Explorer: every database of a connection can be opened, each one can be refreshed from its context menu, and a Keys folder lists the primary and unique keys.
- Explorer: choose which tables and views to show, from the context menu of a database or schema or directly on a table (like DataGrip). The choice is saved per connection and database; Show all tables clears it.
- Oracle: Explain and Analyze open a plan tab from `EXPLAIN PLAN` and `DBMS_XPLAN`, with the actual plan from the run statistics.
- Grid: the cell editor follows the column type (numbers refuse letters and step with the arrow keys, booleans cycle through true, false and NULL, dates step by day) and checks the value while you type.
- Grid: a popup picks true, false or NULL, a date and time popup opens from a button next to the editor, and a DEFAULT choice gives the cell the default value of its column.
- Results: a long, multi-line or JSON value selected in the grid opens a resizable preview pane on the right with the full text (JSON indented), editable and validated when the cell can be edited.

### Changed

- Explorer: tables and views are sorted A to Z, with names starting with an underscore first.
- The properties panel on the right is resizable with a splitter, like the left panel.
- SQuilL runs one instance per user: starting it a second time shows the running window.
- Built on .NET 11 GA instead of RC3.

### Fixed

- Explorer: only the first database of a connection could be expanded.
- The environment colour (Development, Staging, Production) now follows the tab on screen, including in the query view, instead of the explorer selection.
- PostgreSQL: jsonb operators (`#>`, `#>>`, `#-`, `?`, `?|`, `?&`, `@?`, `@@`) are no longer flagged as errors in the editor.

## [0.2.0] - 2026-11-10

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- Query execution plan: Explain and Analyze open a plan tab (tree, graph and text views, relative cost, estimated and actual rows, warnings) on SQLite, PostgreSQL, MySQL and SQL Server.
- SQL completion: after `JOIN` the popup offers each related table with its alias and the `ON` condition built from the foreign keys (one row per key, composite keys, self joins), and the popup opens by itself after `JOIN `.
- SQL completion: statement snippets (`sel`, `ins`, `upd`, `del`, `cte`, `crt`), documentation text on items, functions in the popup, and the keyword case setting is followed.
- macOS: the menu moves to the system menu bar, with a SQuilL application menu (About, Settings, Check for updates, Hide, Quit) and Cmd shortcuts.
- macOS: a double click on the title bar zooms the window.

### Changed

- SQL completion: items are ranked by keys, usage and relatedness, and the join keywords offered follow the engine (no `FULL JOIN` on MySQL).
- On a narrow window the Properties panel hides below 1280 px, toolbars scroll sideways and the designer's column table scrolls instead of squeezing its columns.

### Fixed

- SQL completion: tables outside the default schema are inserted schema-qualified, and a column name shared by two tables is inserted qualified.
- Texts drawn over each other or cut without an ellipsis in the table designer, the toolbars, the connection editor and Settings.

## [0.1.0] - 2026-11-09

### Added

- Script files: `Ctrl+O` opens a `.sql` file in a query tab, `Ctrl+S` / `Ctrl+Shift+S` save it, the tab shows a dirty dot, closing or quitting asks `Save` / `Don't save` / `Cancel`, a file changed on disk reloads or offers `Reload` / `Keep mine`, and the File menu lists the last 20 files.

- SQL client for SQLite, PostgreSQL, MySQL / MariaDB and SQL Server, built on .NET 11 with Native AOT.
- WinUI 3 head for Windows and Avalonia head for macOS and Linux, sharing one view-model layer.
- SQL editor with syntax highlighting, formatting, snippets and `@parameter` prompts, plus an integrated terminal.
- Schema explorer showing tables, views and routines, with the definition script of each object.
- Result grid with export, display formats and large-result handling.
- Inline data editing on plain `SELECT` results: edits are previewed as SQL and committed in one transaction.
- Schema designer for columns, indexes and foreign keys, with the generated DDL previewed before it runs.
- ER diagram per schema with SVG export and remembered box positions.
- Saved connections with secrets in the OS store, TLS options and SSH tunnels.
- Query history.
- French and English interface, switchable in Settings, with light and dark themes.
- Engine parity across the four databases, checked against real servers.
- Windows installer (`Setup.exe`) and automatic updates from GitHub Releases: stable and beta channels, delta downloads, applied only after a click; your data in `%APPDATA%\SQuilL` is kept on update and uninstall.
