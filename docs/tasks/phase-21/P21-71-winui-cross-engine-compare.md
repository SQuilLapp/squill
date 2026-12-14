# P21-71 - WinUI: mapping review step and equivalent rows in the schema compare view

Status: done
Depends on: P21-70

## Goal
Show the cross-engine mode of P21-70 in the WinUI schema compare view.

Exists today: `Views/SchemaCompareView.cs` (WinUI).

## Design decisions (final)
- The mapping review as a panel replacing the result list until accepted (rows with accept check and override combo built in code), then the usual layout with `Equivalent` rows muted and their mapping in the detail pane.

## Out of scope
- Avalonia (P21-72).

## Tasks
- [x] Text-check tests; publish and drive (recipe 3): SQLite scenario -> empty PostgreSQL container database, accept, run the script, compare again.

## Acceptance criteria
- Recipe 2 and 3 acceptance (WinUI).

## Risks
- None specific.

## Open points (defaults)
- None.

## Suggested commit message
Show the cross-engine mapping review in the WinUI schema compare view

## Done notes
- Code: `Views/SchemaCompareView.cs` (WinUI): a review panel (`_review`, one card per `vm.Review` row with an accept check and an override combo of plain strings) covers the body while `State == Reviewing`; `vm.CrossRows` fill the left list (verdict word and name, muted at 0.6 opacity for Equal / Equivalent, tap shows the mapping or reason in the detail strip); `PairMessage` shows in the empty text. New keys `compare.review.*` (EN and FR). Test: `Compare_view_draws_the_cross_engine_review_and_rows_in_code`.
- Verified: build 0 warnings, 5552 tests green, `eng/check-aot-warnings.ps1 -Head WinUI` baseline only. Driven on the published exe (dark, English): SQLite `ventes.db` -> empty PostgreSQL 17 container database: review listed the two NUMERIC columns, accept, comparison listed 6 `ONLY IN SOURCE` tables, `Run on the target` created the 6 tables, compare again showed EQUAL and EQUIVALENT rows.
- Not driven: light theme and French capture, production confirmation, override combo, the right-hand detail strip (the window clipped the right side at the 1440 px capture size; this clipping of the header exists without this card). The container was switched to `trust` authentication for the drive (typing the password into the connection dialog did not work through UI Automation).
