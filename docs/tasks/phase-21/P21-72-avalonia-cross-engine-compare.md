# P21-72 - Avalonia: mapping review step and equivalent rows in the schema compare view

Status: done
Depends on: P21-70, P21-71

## Goal
Same as P21-71 in the Avalonia head; then README, ADR 0015 and `docs/ideas.md` updates (the first pair is built; the rest of the analysis stays open).

Exists today: `Views/SchemaCompareView.cs` (Avalonia).

## Design decisions (final)
- Same panel and rows as P21-71.

## Out of scope
- WinUI.

## Tasks
- [x] Headless tests; publish and drive (recipe 3).
- [x] README compare line, ADR 0015 note, the index section "Cross-engine schema compare" gets a line "first pair built by P21-67 ... P21-72", `CHANGELOG.md` line.

## Acceptance criteria
- Recipe 2 and 3 acceptance (Avalonia).

## Risks
- None beyond P21-71.

## Open points (defaults)
- Owner: which pair next (default PostgreSQL -> SQLite or MySQL -> PostgreSQL, decided later).

## Suggested commit message
Show the cross-engine mapping review in the Avalonia schema compare view

## Done notes
- Code: `Views/SchemaCompareView.cs` (Avalonia) mirrors P21-71: review panel while `State == Reviewing`, `vm.CrossRows` rows (verdict word, muted at 0.6 opacity for Equal / Equivalent, press shows the detail), `PairMessage` in the empty text. Test: `SchemaCompareUiTests`.
- Verified: build 0 warnings, all tests green (Presentation re-run alone after one intermittent failure of the i18n scanner, fixed by assigning brushes outside object initializers), `eng/check-aot-warnings.ps1 -Head Avalonia` baseline only. Driven on the published exe (dark, English, 1440 px): SQLite `ventes.db` -> empty PostgreSQL 17 container database: review listed the two NUMERIC columns, accept, comparison listed 6 `ONLY IN SOURCE` tables, `Run on the target` ran 9 statements, compare again showed EQUAL (muted) and EQUIVALENT rows and `no change needed`. The container ran with `trust` authentication for the drive.
- Not driven: light theme, French, production confirmation, override combo, detail strip on a pressed row.
