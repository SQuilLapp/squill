# P21-124 - MySQL / MariaDB: a schema dump restores into the connected database

Status: done
Depends on: P21-48, P21-49

## Goal
Bug found by P21-98 (`docs/ideas.md`, entry dated 2026-12-04): `SchemaDumpFlowTests.DumpAndRestore_GivesTheSameSchemaAndRows` fails on `mysql:8.4` and `mariadb:11.4` with "Table 'sd_parent' already exists". On MySQL a schema **is** a database, and `SchemaDumpWriter` qualifies every object with the source database (`` `squill`.`sd_parent` ``), so running the script on a connection to another database recreates the tables in the source database. Worse, with "drop if exists" the script drops the **source** tables. Make a MySQL / MariaDB dump write unqualified names for the objects of the dumped database, so it restores into whatever database the restoring connection uses (what `mysqldump` without `--databases` does). PostgreSQL and SQL Server are not affected (their schema, `public` / `dbo`, exists in the target database), SQLite never qualifies across files.

Exists today (checked in the code):
- `src/Squill.Presentation/Dump/SchemaDumpWriter.cs` qualifies with `SqlQuoting.QualifiedName(t.Schema, t.Name, dialect)` in four places: `DROP VIEW` / `DROP TABLE IF EXISTS` (`DropIfExists`), the `INSERT INTO` and the `SELECT ... FROM` of `WriteRowsAsync`, and indirectly through `TableDesign.FromTable(t)` (keeps `t.Schema`) for `generator.CreateTable(design)` and the late `generator.Alter(without, full)` of a foreign key cycle. Views go through `DefinitionScript.View(dialect, v)`, which writes `CREATE VIEW <QualifiedName(view.Schema, ...)>`; routines through `DefinitionScript.Routine` (MySQL: `CREATE PROCEDURE|FUNCTION {routine.Signature}`, the signature is unqualified).
- `src/Squill.Sql/Ddl/DdlWriter.cs`: `CREATE TABLE` uses `QualifiedName(table.Schema, ...)`, indexes `ON` the same qualified name, and `REFERENCES {QualifiedName(f.ReferencedSchema, ...)}`; `SqlQuoting.QualifiedName` writes the bare quoted name when the schema is null or empty. `MySqlDdlGenerator.Alter` qualifies with `original.Schema`.
- `src/Squill.Data.MySql/MySqlSchemaReader.cs` reads only `database()`: every `TableInfo.Schema`, `RoutineInfo.Schema` and `SchemaSnapshot` default schema is the connected database name; foreign keys keep `REFERENCED_TABLE_SCHEMA` (the same database, or another one for a cross-database key). `DatabaseDialect.MySql` covers MySQL and MariaDB (`ConnectionProfile.MariaDb` flag).
- Restore of a SQL file (P21-49) runs the script on the session connection, so unqualified names land in the connected database.
- Tests: `tests/Shared/SchemaDumpFlowScenario.cs` (dump from `squill`, restore into `squill_dump_target` created by `create database`, compare schema and rows) linked into the MySQL, PostgreSQL, SQL Server and SQLite test projects; `tests/Squill.Data.MySql.Tests/SchemaDumpFlowTests.cs` (Docker-gated, `MySqlFixture`, `SQUILL_MYSQL_IMAGE` switches to MariaDB); unit tests `tests/Squill.Presentation.Tests/Dump/SchemaDumpWriterTests.cs` with a `SchemaOnlyConnection` fake (PostgreSQL cases).

## Design decisions (final)
- **Only `DatabaseDialect.MySql`** changes; the other dialects write exactly what they write today (their unit and Docker tests stay green unchanged).
- On MySQL, `SchemaDumpWriter` drops the schema of every object whose schema is the dumped database (`schema.DefaultSchema`, compared case-insensitively): one private helper used for the `DROP` names, the `INSERT INTO` / `SELECT ... FROM` names, the `TableDesign` handed to `CreateTable` / `Alter` (`design with { Schema = null }` and each foreign key `with { ReferencedSchema = null }` when it equals the dumped database), and the view handed to `DefinitionScript.View` (`v with { Schema = null }`). Compute the foreign key cycle (`deferred`, `Same(...)`) on the original `TableInfo` as today, strip only what is written.
- A foreign key to **another** database keeps its qualified `REFERENCES` (it is a real cross-database reference).
- The header comment says the target: add one line `-- Names are not qualified: the script restores into the database it is run on.` for MySQL only (plain comment, not user-visible UI text, like the existing header lines).
- No change to `DdlWriter`, `SqlQuoting`, the generators or the schema reader: the fix stays in the writer.

## Out of scope
- View **bodies**: MySQL stores `VIEW_DEFINITION` with fully qualified references (`` `squill`.`sd_parent`.`id` ``), so a restored view still reads the source database's tables when both exist on the same server. Rewriting view bodies needs a parser pass: write it as a proposed follow-up card in the Done notes (with what was observed, if a view was dumped during the run).
- Triggers (the dump does not write them today), a "target database" option in the dump dialog, PostgreSQL / SQL Server dumps into another schema.

## Tasks
- [x] Tests first (must fail on the current code), `tests/Squill.Presentation.Tests/Dump/SchemaDumpWriterTests.cs` with the `SchemaOnlyConnection` fake (`ServerVersion` is fine for MySQL too): a MySQL snapshot `new SchemaSnapshot("squill", [...])` with a parent, a child referencing it, a two-table foreign key cycle, an index, a view (`Definition` = `select 1`) and `DumpOptions { DropIfExists = true }`; assert the script contains `` CREATE TABLE `sd_parent` ``, `` REFERENCES `sd_parent` ``, `` DROP TABLE IF EXISTS `sd_parent` ``, `` CREATE VIEW `v` `` and the late `ALTER TABLE` unqualified, and does not contain `` `squill`. ``. Add a foreign key whose `ReferencedSchema` is `other`: it stays `` `other`.`x` ``. Add one PostgreSQL assertion that `"public".` is still written (no change for other dialects).
- [x] Implement in `SchemaDumpWriter` (comment the why in one line: on MySQL the schema is the database, so a qualified dump cannot be restored elsewhere).
- [x] Docker-gated proof: `rtk pwsh eng/run-docker-tests.ps1 -Engine mysql -Filter '--filter-class *SchemaDumpFlowTests'`, then `-Engine mariadb` with the same filter; both must pass (they fail before the fix with "Table 'sd_parent' already exists": record that first run in the Done notes). Then the full `-Engine mysql` and `-Engine mariadb` runs to check nothing else broke; write any unrelated failure in the Done notes, do not fix it here. Also run `-Engine postgres` and `-Engine sqlserver` with the same filter (unchanged behaviour). A skipped Docker test is never reported as verified.
- [x] Remove the "Bug: schema dump restore on MySQL / MariaDB" entry from `docs/ideas.md` (and add the view-body follow-up there only if it is not written as a card).
- [x] Recipe 2 acceptance: `rtk dotnet build Squill.slnx -c Release -warnaserror`, `rtk bypass dotnet test --solution Squill.slnx -c Release`; no head code changes, so no AOT publish and no drive.
- [x] Close everything: containers left by the Docker runs (`podman ps -a` lists nothing of this card), `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 2 acceptance ([recipe.md](recipe.md)).
- The new unit test fails before the fix and passes after; the existing PostgreSQL and SQLite dump tests pass unchanged.
- `SchemaDumpFlowTests.DumpAndRestore_GivesTheSameSchemaAndRows` passes for real on `mysql:8.4` and `mariadb:11.4`, and still on PostgreSQL and SQL Server.
- `docs/ideas.md` no longer lists the bug.

## Risks
- **Dumps made before the fix** stay qualified: restoring one into another database still hits the source database. Mention it in the `CHANGELOG.md` unreleased section (one line: MySQL / MariaDB dumps now restore into the connected database).
- **Case of database names**: `lower_case_table_names` differs between servers; compare the schema case-insensitively, as `Same` already does.
- **A dump of a snapshot that lists objects of several databases** cannot happen today (the reader reads `database()` only); the helper must still leave any other schema qualified.

## Suggested commit message
Restore MySQL and MariaDB schema dumps into the connected database

## Outcome
- Diagnosis checked in code: all claims held (qualification at the four places in `SchemaDumpWriter`, `TableDesign.FromTable` keeping `Schema`, unqualified routine signatures). No wrong diagnosis found.
- Fix kept in `SchemaDumpWriter` only: `bare` (= `DefaultSchema` on `DatabaseDialect.MySql`, else null) and two helpers, `Bare` and `BareDesign`. The foreign key cycle is computed on the original design, only what is written is stripped.
- Before the fix, `-Engine mysql --filter-class *SchemaDumpFlowTests` failed (`DumpAndRestore_GivesTheSameSchemaAndRows`, "Table 'sd_parent' already exists" path in `SchemaDumpFlowScenario`); after the fix it passes on mysql, mariadb, postgres and sqlserver. The new MySQL unit test failed before the fix too.
- View bodies are not rewritten (out of scope). Not observed in a run (no view in the flow scenario). Proposed follow-up card: rewrite `` `db`.`table` `` references inside MySQL view definitions when dumping (needs a parser pass).
