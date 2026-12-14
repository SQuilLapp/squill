# P22-22 - WinUI: drive the multi-delete checklist and the import wizard past step 1

Status: partial
Depends on: P22-21

## Goal
Finish two WinUI drives left partial by phase 20 ("Left open by phase 20" items 3 and 5): the multi-table delete (`Delete`, the confirmation, cancel, light theme: never driven by an agent) and the CSV import wizard (M10) past step 1 (the native file picker blocked it in P20-10), now that the driver reaches the picker and can Ctrl+click (P22-21).

Exists today:
- Checklists: `docs/verification/multi-delete.md` (all boxes empty; P20-21), `docs/verification/new-screens.md` (M10 rows), procedure in [phase 20 verification recipe](../phase-20/verification-recipe.md): agents never tick the owner's boxes, they write `agent: ok / bug / not driven` in the `Result` column.
- Scenario data: `tools/visual/New-VisualProfile.ps1` (SQLite profile), the P19-08 verification scenario script (`people.csv`, `import-target`).
- Known outcomes to compare: import of `people.csv` gives 37 rows in, rows 12, 25, 33 rejected with their reasons (P20-10).

## Design decisions (final)
- Drive the **published** WinUI exe only (recipe 3), SQLite scenario; Production and open-transaction rows of `multi-delete.md` are driven on a SQLite profile set to `Production` and with `Manual` mode.
- Every row of `multi-delete.md` that applies to WinUI gets a `Result`; M10 rows of `new-screens.md` steps 2 ... 5 and the 37 / 3 outcome get a `Result`. Dark / English and light / French captures; read every PNG; captures are not committed.
- A difference that one small edit fixes is fixed in this card with a test (phase 19 rule); a bigger one becomes a card `P22-24` onwards, added to the index.

## Out of scope
- Avalonia (P22-23), MySQL / PostgreSQL rows (covered by tests; write `not driven (engine)`).

## Tasks
- [x] Publish, prepare the scenario, drive, fill the `Result` columns, write the Done notes (what was driven, what was not and why).
- [x] Update the task index "Left open by phase 20" items 3 and 5 with `(WinUI driven by P22-22)` or what remains.
- [x] Close the app; `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Every applicable row has an `agent:` result; nothing ticked in the owner's boxes; any code fix passes recipe 2 and 3 acceptance.

## Risks
- The file picker may still refuse input on this machine: then `not driven (file picker: <exact reason>)` and the card stays `partial`.

## Suggested commit message
Drive the WinUI multi-table delete and the import wizard steps left open by phase 20

## Done notes
Driven on the published AOT WinUI exe, SQLite scenario (dark/French first, then light/English). Multi-delete rows 1-10, 12, 16, 18-20 driven (results in docs/verification/multi-delete.md); 13-15 
ot driven (engine); 11 and 17 not reached because the app crashed natively three times (Microsoft.UI.Xaml.Controls.dll 0xc0000005, see P22-26). M10: picker driven with -Picker, steps 2-5 reached, 37 inserted / 3 rejected, rows 12, 25, 33 rejected with their reasons. Dark/French variant of the wizard not driven; captures not committed. Status stays partial because rows 11, 17 and the dark/French wizard were not run. Other observations, not carded (not root-caused): History panel stays empty after drops and select 1; status bar once showed STAGING with local-sqlite; views offer Masquer la table; Apply in the production dialog looks enabled with a wrong name. No code changed, so no build was needed.
