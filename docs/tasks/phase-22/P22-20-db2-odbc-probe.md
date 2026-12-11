# P22-20 - DB2 LUW: proof of concept on the own ODBC layer (decision card)

Status: todo
Depends on: P21-104

## Goal
Next engine of `docs/ideas.md` after ClickHouse. [other-engines.md](../../poc/other-engines.md) gives DB2 LUW the verdict "go through the ODBC layer (P21-103, P21-104)" but **DB2 itself was never probed** (no container was started). Prove or refute it: start a DB2 Community container on Podman, run the existing ODBC layer of `Squill.Data.Informix` against it from a throw-away probe, and write the report with a verdict and the cards to write next. No product code (recipe 5).

Exists today (checked in the code):
- `src/Squill.Data.Informix`: every ODBC type is `internal` - `OdbcNative` (`LibraryImport` on `db2cli64.dll`), `IOdbcApi` / `OdbcApi`, `OdbcConnection` (`OpenAsync(connectionString)`, `ExecuteAsync(sql, parameters)`, `BeginAsync`, `CommitAsync`, `RollbackAsync`), `OdbcReader`, `OdbcValue`, `OdbcParameter`, `CancelGate`, `OdbcException` (`SqlState`, `NativeError`), `ClidriverLocator` (`SQUILL_CLIDRIVER`, else `<app>/clidriver`), `OdbcConnectionString.Build(host, port, database, user, password)` (already the plain DB2 CLI format: `DATABASE=..;HOSTNAME=..;PORT=..;PROTOCOL=TCPIP;UID=..;PWD=..`).
- `eng/Clidriver.targets` (`Net.IBM.Data.Db2` 10.0.0.400 `PackageDownload`, copies `clidriver` on win-x64 publish); the owner accepted shipping `clidriver` on 2026-11-27 (P21-10, P21-106), with the IBM licence screen of P21-110.
- Test fixture precedent: `tests/Squill.Data.Informix.Tests/InformixFixture.cs` (`FindClidriver()` from `SQUILL_CLIDRIVER` or the NuGet cache).
- Desk research only (other-engines.md): image `icr.io/db2_community/db2`, `--privileged`, `LICENSE=accept`, `DB2INST1_PASSWORD`, `DBNAME`; catalog in `SYSCAT.*`; default port 50000.

## Design decisions (final)
- Probe `tools/Squill.AotProbe.Db2` (in no solution, `TreatWarningsAsErrors=false` and `ManagePackageVersionsCentrally=false` like the other probes) that compiles the ODBC source files of `Squill.Data.Informix` by link (`<Compile Include="../../src/Squill.Data.Informix/Odbc*.cs" />` plus what they need), so no product visibility changes. It: connects, prints the server version (`SELECT service_level FROM SYSIBMADM.ENV_INST_INFO`), reads `DECIMAL(18,3)`, `TIMESTAMP(6)`, `VARCHAR`, `CLOB`, `BLOB`, `BOOLEAN`, `XML` (as text), runs a parameter query, a `BEGIN` / `ROLLBACK` cycle through `OdbcConnection`, cancels a long query, and lists tables from `SYSCAT.TABLES`.
- Published Native AOT (win-x64) and run against the container; IL warnings counted.
- If the container does not start on Podman (privileged mode, WSL kernel), the card stops with verdict `not verified (container)` and the exact errors; no other image is tried without the owner.
- Report `docs/poc/db2.md`: measured results, licence notes (Db2 Community Edition terms, desk), what a provider needs (schema reader over `SYSCAT`, dialect, how to share the ODBC layer: move it to a new `Squill.Data.Odbc` project or `InternalsVisibleTo` - pick one with the reason), verdict `go` / `go through ...` / `no go`, and the next cards with sizes (provider, schema reading, dialect, registration and heads).

## Out of scope
- Any product code, z/OS and IBM i, Linux / macOS clidriver.

## Tasks
- [ ] Pull and start the container (record image digest and size; it is several GB: not added to `all`), wait until the database is ready (record the time).
- [ ] Write and publish the probe, run it, quote its output in the report.
- [ ] Write `docs/poc/db2.md`; update `docs/poc/other-engines.md` DB2 row with a link; add the proposed cards to the Done notes (not to the index: the owner picks).
- [ ] Remove the container (keep the image; write its size in the report); `rtk dotnet build-server shutdown`.

## Acceptance criteria
- Recipe 5 ([phase 21 recipe](../phase-21/recipe.md)): every claim measured or marked `not verified`; verdict and next cards written.

## Risks
- The DB2 image needs `--privileged`; Podman on WSL may refuse it. That outcome is a valid result of the card.

## Notes (2026-12-11, blocked, status stays todo)
- Checked: Podman 5.6.2 is installed and `icr.io` answers (HTTP 401 on `/v2/`, the usual token challenge). No container was started, no image pulled, nothing created; the seven pre-existing containers were not touched.
- Blocker: the Db2 Community image refuses to start without `LICENSE=accept` (desk research, not verified here), and the card does not say that the owner accepts the IBM Db2 Community Edition terms. Accepting a licence is the owner's decision.
- Proposed fix: the owner either accepts the Db2 Community Edition terms (and the card then states "the owner accepted `LICENSE=accept` on <date>"), or tells us to skip DB2. Then rerun the card unchanged.
- Unverified: image name and tag, `--privileged` need on this Podman, image size, startup time, every ODBC behaviour listed in the design.

## Suggested commit message
Probe DB2 LUW through the own ODBC layer and record the verdict
