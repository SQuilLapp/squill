# P21-98 - MariaDB: SQL corpus JSON operators and the TLS test premise

Status: done
Depends on: P21-01

## Goal
Two shared MySQL tests fail on `mariadb:11.4` for reasons that are not product bugs: `SqlCorpusTests` contains `j -> '$.a'` and `->>` (MariaDB has no such operators, only `json_extract`), and `OpenAsync_TlsVerifyFull_RejectsSelfSignedCertificate` expects a self-signed server certificate while the MariaDB container serves no TLS. Make both tests explicit about the engine: split the corpus statement into a MySQL-only list, and start the MariaDB container with a self-signed certificate (`--ssl-cert`, `--ssl-key`) or skip the TLS test with a stated reason.

## Design decisions (final)
- No product code change unless the formatter or completion rejects a statement MariaDB accepts.
- A skipped test names its reason; it is never counted as verified.

## Out of scope
- Plans (P21-02), the activity reader (P21-97).

## Tasks
- [x] Split the corpus; give the container a certificate or skip the TLS test with a reason.

## Acceptance criteria
- Recipe 2 common acceptance; `rtk pwsh eng/run-docker-tests.ps1 -Engine mariadb` shows no failure except P21-02 and P21-97 ones.

## Suggested commit message
Make the MySQL corpus and TLS tests engine-aware for MariaDB

## Outcome
- Corpus: instead of a second file, `SqlCorpusScenario.RunAsync` takes an optional `skip` filter; the MySQL corpus test skips the `->` / `->>` entry on MariaDB (it stays validated on MySQL; not verified on MariaDB).
- TLS: the card diagnosis ("the MariaDB container serves no TLS") was wrong. MariaDB 11.4 auto-generates a self-signed certificate, and with `VerifyFull` the connector accepts it through password-based certificate verification, so the premise of `OpenAsync_TlsVerifyFull_RejectsSelfSignedCertificate` holds on MySQL only. The test now skips on MariaDB with a stated reason (`Assert.SkipWhen`).
- Found, not fixed (out of scope, fails on MySQL 8.4 too): `SchemaDumpFlowTests.DumpAndRestore_GivesTheSameSchemaAndRows` fails with "Table 'sd_parent' already exists" because the dump qualifies every object with the source database (`squill`.`sd_parent`), so restoring into another database recreates them in the source. Needs its own card.
