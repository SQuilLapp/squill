# P21-41 - Presentation: follow a foreign key from a grid cell, and back to the referencing rows

Status: done
Depends on: none

## Goal
From a cell of a foreign key column, open the referenced row; from a row of a referenced table, list and open the rows that reference it (DataGrip "Go to referenced / referencing data", DBeaver "References" panel).

Exists today: `SchemaSnapshot` with foreign keys (`ForeignKeyInfo`, composite keys); `EditableSourceAnalyzer` knows the single source table of a plain `SELECT`; query tabs run SQL. No navigation from a cell.

## Design decisions (final)
- Available only when the result's source table is known (`EditableSourceAnalyzer` result, even when the result is not editable for another reason such as a missing key column) and the FK columns are all in the result.
- `ResultViewModel.ForeignKeysAt(column)` -> the FKs whose columns include it; `OpenReferencedRowCommand(row, fk)` opens a new query tab (same connection) with `SELECT * FROM <parent> WHERE <pk cols> = :p1 [AND ...]`, the values bound as parameters (no literal in the text, no prompt: values pre-filled and run directly).
- `ReferencingTables(row)` -> the FKs of other tables pointing to the source table; `OpenReferencingRowsCommand(row, fk)` runs `SELECT * FROM <child> WHERE <fk cols> = ...` the same way. A `NULL` key disables the command.
- Quoting through `SqlQuoting`; schema-qualified names where needed (P14-03 rule).

## Out of scope
- Heads (P21-42), an inline references panel under the grid.

## Tasks
- [x] Tests on the SQLite scenario: single and composite FK, NULL key disabled, unknown source disabled, referencing list content, generated SQL per dialect.

## Acceptance criteria
- Recipe 2 common acceptance.

## Risks
- A result with a renamed column (`SELECT a AS b`) must not match the FK: match on the source column name from the analyzer, not the header.

## Open points (defaults)
- Open in a new tab (default) rather than replacing the current result.

## Done notes
- `EditableSourceAnalyzer.MapSource` (new, no key required) feeds `ResultViewModel.SetSource`; `ForeignKeysAt`, `ReferencingTables`, `OpenReferencedRowCommand`, `OpenReferencingRowsCommand` and `FollowRequested` live in `ResultViewModel.ForeignKeys.cs`. The workspace opens a tab and runs it with `QueryTabViewModel.PresetValues` (no parameter prompt, session values untouched).
- Table names are schema-qualified whenever the table has a schema (as `SqlSnippets.SelectTop`), so SQLite gives `"main"."parent"`.
- Tests: `QueryTabForeignKeyTests`. Heads untouched (P21-42), so nothing to drive.

## Suggested commit message
Follow foreign keys from a grid cell to the referenced and referencing rows

## Outcome (bug fix after manual test on PostgreSQL)
- Symptom: "Aller à la ligne référencée" opened `... WHERE "id" = :p1` and PostgreSQL answered `42601 syntax error at or near ":"`.
- Root cause: `ResultViewModel.Build` always wrote `:pN`, but only the Oracle, Informix and SQLite tokenizers read `:name` as a parameter. The PostgreSQL, MySQL and SQL Server tokenizers only know `@name`, so `ParameterScanner` found no parameter, `PresetValues` was never consulted and the text went to the server verbatim. SQLite-only tests hid it.
- Fix: the generated text uses `@pN` (`:pN` for Oracle and Informix), a sigil the dialect's tokenizer binds. Shared code only; both heads unchanged (P21-42 needs no change).
- Tests: `FollowedKeys_ExecuteWithBoundParameters_ForEveryDialect` (all six dialects, referenced and referencing commands) runs the real tab path over a recording connection and asserts the executed text has `@p1` (no `:p1`) and one bound `QueryParameter("p1", "1")`. It failed for PostgreSQL, MySQL and SQL Server before the fix. Not driven on a real PostgreSQL container or the published exe.
