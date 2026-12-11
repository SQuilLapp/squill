# P22-25 - ClickHouse driver: SELECT ... FORMAT JSON fails at run time

Status: done
Depends on: P22-24

## Goal
`select 1 format JSON` fails in `ClickHouseDatabaseConnection` ("Attempted to read past the end of the stream") because the driver forces its own result format and the user's `FORMAT` clause overrides it. The server accepts the statement, and the parser accepts it since P22-24.

## Design decisions (final)
- Fix in the driver only: either strip a trailing user `FORMAT name` before sending, or send the driver's format in a way the statement cannot override; pick the smaller. No parser change.

## Out of scope
- Showing the raw JSON/CSV output of a user format.

## Tasks
- [x] Docker-gated test in `tests/Squill.Data.ClickHouse.Tests` that runs `select 1 as n format JSON` and reads one row; then the fix.
- [x] `rtk bypass dotnet build Squill.slnx -c Release -warnaserror`, `rtk bypass dotnet test --solution Squill.slnx -c Release`, `rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse`.

## Suggested commit message
Make ClickHouse queries with a FORMAT clause run despite the driver's own result format
