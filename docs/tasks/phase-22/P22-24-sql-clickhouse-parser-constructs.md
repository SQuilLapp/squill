# P22-24 - Sql: ClickHouse constructs the parser rejects

Status: done
Depends on: P22-18

## Goal
The editor's parser (`SqlParser`, diagnostics) reports an error on valid ClickHouse statements, so a ClickHouse script shows red squiggles on correct SQL. Teach it the constructs below, as P21-12 did for Informix (`SKIP`/`FIRST`, `MATCHES`, `CURRENT ... TO`).

Exists today (found by P22-18, entries marked `-- unsupported: ... (P22-24)` in `tests/Shared/SqlCorpus/clickhouse.valid.sql`; the server accepts every one, proven by `ClickHouseDialectServerTests`):
- Parser errors (message `SQL0001`) on: `FINAL` after a table (`select id from customers final`), `PREWHERE`, `ARRAY JOIN` / `LEFT ARRAY JOIN`, `LIMIT n BY expr`, trailing `SETTINGS k = v` and `FORMAT name`, array literals and subscripts (`[1, 2][1]`), tuple access (`(1, 'a').2`), parametric aggregate calls `quantile(0.5)(x)`, `WITH <expression> AS <name>`.
- `SELECT ... FORMAT JSON` fails at run time in the driver ("Attempted to read past the end of the stream", `ClickHouseDatabaseConnection`): the driver forces its own result format. Out of scope here, but look at it in the same card or card it separately.

## Design decisions (final)
- Parse each construct into the existing syntax tree with the smallest node (a `Dialect == ClickHouse` branch in `SelectParser` / `ExpressionParser`, like Informix); no new statement kinds.
- Remove the `unsupported` line of each corpus entry the card fixes; an entry still not parsed keeps its line.

## Out of scope
- Formatter, completion inside these clauses, DDL (`CREATE TABLE ... ENGINE`) parsing.

## Tasks
- [x] Tests first (parser tests plus the corpus entries), then the parser branches.
- [x] `rtk bypass dotnet build Squill.slnx -c Release -warnaserror`, `rtk bypass dotnet test --solution Squill.slnx -c Release`; `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse` if the corpus changed.

## Suggested commit message
Parse the ClickHouse FINAL, PREWHERE, ARRAY JOIN, SETTINGS and array literal syntax

## Result
- Parsed with `Dialect == ClickHouse` branches: `FINAL`, `PREWHERE` (kept as an `AND` with `WHERE`), `[LEFT] ARRAY JOIN` (an opaque joined table, so its aliases are never unknown columns), `LIMIT n [OFFSET m] BY ... [LIMIT n]`, trailing `SETTINGS` / `FORMAT` (skipped), array literals, tuple access `(..).2`, parametric calls `f(p)(x)`, `WITH <expr> AS <name>` (alias not resolved later). All `unsupported` marks of `clickhouse.valid.sql` were removed; `eng/run-docker-tests.ps1 -Engine clickhouse` passes (38 tests).
- The `SELECT ... FORMAT JSON` driver bug was not fixed here: it is carded as P22-25.
