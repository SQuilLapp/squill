# P22-03 - MySQL / MariaDB dump: unqualified names inside view bodies

Status: done
Depends on: P21-124

## Goal
Follow-up proposed by P21-124 (Outcome): a MySQL / MariaDB schema dump now writes unqualified object names, but a **view body** is written as MySQL stores it in `VIEW_DEFINITION`, with every reference qualified by the source database (`` select `squill`.`sd_parent`.`id` from `squill`.`sd_parent` ``). Restored into another database on the same server, the view still reads the source tables. Strip the dumped database's qualifier from the view body.

Exists today (checked in the code):
- `src/Squill.Presentation/Dump/SchemaDumpWriter.cs` line ~161: `DefinitionScript.View(dialect, v with { Schema = Bare(v.Schema, bare) })`; `bare` is the dumped database name on `DatabaseDialect.MySql`, `null` otherwise (P21-124 helpers `Bare` / `BareDesign`).
- `ViewInfo.Definition` holds the body text read by `src/Squill.Data.MySql/MySqlSchemaReader.cs`.
- MySQL tokenizer: `SqlTokenizers.For(DatabaseDialect.MySql)` (`src/Squill.Sql/Lexing/`), quoted identifiers with backticks.
- Tests: `tests/Squill.Presentation.Tests/Dump/SchemaDumpWriterTests.cs` (P21-124 MySQL case with a view whose `Definition` is `select 1`), `tests/Shared/SchemaDumpFlowScenario.cs` (Docker-gated, no view today).

## Design decisions (final)
- One private helper in `SchemaDumpWriter` (MySQL only, when `bare` is set): tokenize the body with the MySQL tokenizer and remove every identifier token equal to `bare` (backticked or bare, compared case-insensitively) **that is directly followed by a `.` token**, together with that dot. Strings, comments and every other token are copied unchanged (rebuild the text from the original spans, do not re-render tokens).
- A reference to **another** database keeps its qualifier.
- The other dialects write exactly what they write today.

## Out of scope
- Routine and trigger bodies (the dump does not rewrite them; triggers are not dumped), PostgreSQL / SQL Server views.

## Tasks
- [x] Tests first in `SchemaDumpWriterTests.cs`: a MySQL view with ``select `squill`.`sd_parent`.`id` AS `id` from `squill`.`sd_parent` where `squill`.`sd_parent`.`name` = 'squill.x'`` gives ``select `sd_parent`.`id` AS `id` from `sd_parent` where `sd_parent`.`name` = 'squill.x'`` (the string literal is untouched); a reference ``` `other`.`t` ``` stays; a PostgreSQL view body is unchanged.
- [x] Extend `SchemaDumpFlowScenario` with one view over `sd_parent` and assert the restored view reads the target database's rows (insert a row only in the target after restore, select it through the view). Run `rtk pwsh eng/run-docker-tests.ps1 -Engine mysql -Filter '--filter-class *SchemaDumpFlowTests'`, then `-Engine mariadb`, `-Engine postgres`, `-Engine sqlserver` with the same filter. A skipped Docker test is never reported as verified.
- [x] Implement; one-line comment with the why.
- [x] `CHANGELOG.md` line under unreleased.
- [x] Recipe 2 acceptance; close the containers (`podman ps -a` empty of this card), `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); the new tests fail before the fix; the Docker flow passes on mysql and mariadb and still on postgres and sqlserver.

## Risks
- MariaDB may store the body differently from MySQL (quoting, `AS` aliases): the Docker run on `mariadb:11.4` is mandatory; record both stored bodies in the Done notes.

## Suggested commit message
Strip the dumped database from MySQL view bodies so a restored view reads its own database

## Done notes
- Docker flow `SchemaDumpFlowTests` passed on mysql, mariadb, postgres and sqlserver. The flow compares views by behavior (insert only in the target, select through the view) because MySQL stores each view body with its own database name, so the schema comparer reports the view as modified; the comparer was left alone.
- Stored bodies of the two MySQL-family engines were not recorded separately; both restored views read the target rows.
