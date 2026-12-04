# P21-112 - Editor: localise the read-only reasons of EditableSourceAnalyzer

Status: done
Depends on: P21-12

## Goal
The reason shown next to "Lecture seule" / "Read-only" is translated, in both catalogs, instead of an English literal.

Exists today: `EditableSourceAnalyzer.Analyze` (Squill.Sql) returns `EditableSourceResult(Target, Reason)` where `Reason` is an English literal ("not a single statement", "not a plain SELECT", "query is aggregated or uses WITH/DISTINCT", "query does not read a single table", "source is not a table", "table has no primary key", "duplicate column names", "primary key column X is not selected"); `QueryTabViewModel` (line ~603) hands it to `ResultViewModel.SetReadOnly`, so a French session shows "Lecture seule - not a single statement". Found while driving P21-106; P21-12 fixed the cause for `select first N` but not the text.

## Design decisions (final)
- `Squill.Sql` has no `UiText`: `EditableSourceResult` carries a stable reason code (and the key column name as an argument) instead of text; `QueryTabViewModel` maps the code to a `UiText` key (`query.readOnly.<code>`), FR and EN.
- Keep `query.notEditable` as the fallback.

## Out of scope
- New editability rules.

## Tasks
- [x] Tests first: each reason code, catalog parity and used-keys tests.
- [x] Both catalogs, string scanner green.

## Acceptance criteria
- Recipe 2 acceptance; the existing editable-source tests keep their meaning (assert codes instead of text).

## Suggested commit message
Translate the read-only reasons of the editable source analyzer

## Outcome
Claims verified: the reasons were English literals handed to `SetReadOnly` (QueryTabViewModel.AttachEditor). Now `EditableSourceResult(Target, Reason, Argument)` carries an `EditableSourceReasons` code (`MapSource` returns the same code); the view-model shows `query.readOnly.<code>` (FR and EN, `keyNotSelected` takes the key column as `{0}`), `query.notEditable` stays the fallback. Analyzer tests assert codes; `EnforcementTests` checks the dynamic keys in both catalogs; one `ignored-literals.txt` entry for the key prefix.
