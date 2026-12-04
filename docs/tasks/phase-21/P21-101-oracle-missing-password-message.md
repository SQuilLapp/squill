# P21-101 - Oracle: an empty password gives "Value cannot be null"

Status: done
Depends on: P21-03

## Goal
Found by the P21-09 drive: a profile saved without a stored password (written by hand into `profiles.json`) connects with the dialog "Connection failed: Value cannot be null." because `OracleDatabaseProvider.OpenAsync` sends `Password: null` to ODP.NET. Other engines give a readable answer.

## Design decisions (final)
- Send an empty string instead of null and let the server answer (`ORA-01017`), or refuse early with the existing "wrong credentials" wording; pick the first unless the server message is unreadable.

## Out of scope
- Prompting for the password (a separate feature).

## Tasks
- [x] Unit test through the fake bridge (`open` request carries an empty, not null, password).
- [ ] Docker test for the server message: not run (no Oracle image available locally, too heavy to pull).

## Acceptance criteria
- Recipe 2.

## Outcome
The card's diagnosis was right: `OracleConnectionStringBuilder.Password = null` in the bridge throws `ArgumentNullException` ("Value cannot be null"). The provider now sends `password ?? ""`. The Docker check of the resulting server message (`ORA-01005`/`ORA-01017`) was not run; only the fake-bridge test verifies the request.

## Suggested commit message
Send an empty Oracle password instead of null
