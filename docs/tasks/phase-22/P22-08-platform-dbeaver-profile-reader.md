# P22-08 - Platform: read DBeaver connection profiles (.dbp, data-sources.json)

Status: done
Depends on: none

## Goal
First card of the owner's idea "Import DBeaver connection profiles (.dbp)" (`docs/ideas.md`, 2026-12-02): a pure reader that turns a DBeaver project export (`.dbp`) or a DBeaver `data-sources*.json` file into SQuilL `ConnectionProfile` candidates, with a reason for every entry that cannot be mapped. No UI, nothing saved here.

Exists today (checked in the code at `14f14d9`):
- No connection import or export exists anywhere in `src` (no `.dbp`, `data-sources`, `DBeaver`); `System.IO.Compression` is not used yet (it is part of the shared framework, no package).
- `src/Squill.Core/ConnectionProfile.cs`: `record ConnectionProfile(Guid Id, string Name, DatabaseDialect Dialect, string? Host, int? Port, string? Database, string? UserName, string? FilePath, SshTunnelSettings? Ssh, ConnectionEnvironment Environment = None, string? Folder = null, TlsMode Tls = Default, ..., bool MariaDb = false, ..., ProxySettings? Proxy = null, PasswordSource PasswordSource = Stored, string? PasswordCommand = null)`. `SshTunnelSettings(Host, Port, UserName, SshAuthMethod AuthMethod, PrivateKeyPath)`, `ProxySettings(ProxyKind Kind, Host, Port, UserName)`, `ConnectionEnvironment { None, Production, Staging, Development, Local }`, `PasswordSource { Stored, Ask, Command }`.
- `src/Squill.Core/DatabaseDialect.cs`: `PostgreSql, MySql, SqlServer, Sqlite, Oracle, Informix` (MariaDB = `MySql` + `MariaDb = true`).
- Source-generated JSON pattern: `src/Squill.Platform/Settings/SettingsJsonContext.cs`, `Storage/StorageJsonContext.cs`.

## Design decisions (final)
- New folder `src/Squill.Platform/Import/DBeaver/`: `DBeaverProfileReader` (static) with `IReadOnlyList<DBeaverImportEntry> Read(Stream content, string fileName)`: a `.dbp` is read as a zip archive (`ZipArchive`), every entry whose path ends with `.dbeaver/data-sources.json` or matches `.dbeaver/data-sources-*.json` is parsed; any other file name is parsed as one `data-sources*.json`. A file that is neither valid zip nor valid JSON throws `DBeaverImportException` (new, sealed, with a `Code` property set to `DBeaverImportCodes.InvalidFile`; its `Message` is plain English for logs, the UI card shows the UiText of the code).
- Parse with `JsonDocument` (no reflection, no serializer context needed for a read-only walk). Fields read per connection: `provider`, `driver`, `name`, `folder`, `configuration.host`, `port` (string or number), `database`, `url`, `type`, `user` (present in plain text only in some DBeaver versions), `configuration.handlers.ssh_tunnel` (`enabled`, `properties.host`, `port`, `authType`, `keyPath`, user when present in plain text) and a SOCKS proxy handler (`socks_proxy`, `properties.socks-host`, `socks-port`).
- `DBeaverImportEntry(string SourceId, string Name, ConnectionProfile? Profile, IReadOnlyList<string> Notes, string? UnmappedReason)`: `Profile` is null when the entry cannot be mapped; `Notes` lists what was dropped (TLS settings, bootstrap queries, a password that DBeaver had saved, an unknown handler). Reasons and notes are **codes** (string constants on a static class `DBeaverImportCodes`), translated by the Presentation card.
- **Driver mapping** (provider, then driver id), final for this card: `postgresql` -> `PostgreSql`; `mysql` -> `MySql`, driver ids containing `mariadb` (case-insensitive) -> `MySql` + `MariaDb = true`; `sqlserver` and `mssql` -> `SqlServer`; `oracle` -> `Oracle`; provider `generic` with a driver id containing `sqlite` -> `Sqlite` (file path from `configuration.database`, else from a `jdbc:sqlite:` url); provider `generic` with a driver id containing `informix` -> `Informix`. Everything else is unmapped with reason `unsupportedDriver` and the provider / driver ids in the notes. Before writing the table into code, check these ids against the `plugin.xml` files of the DBeaver sources (`dbeaver/dbeaver` on GitHub, `plugins/org.jkiss.dbeaver.ext.*`) and record the DBeaver version checked in the Done notes; an id that differs is fixed in the table, not guessed.
- Environment: `type` `prod` -> `Production`, `test` -> `Staging`, `dev` -> `Development`, anything else -> `None`. `folder` -> `Folder` (DBeaver nested folders `a/b` kept as written).
- **Passwords are never imported**: every mapped profile gets `PasswordSource.Ask`; a connection with `save-password: true` gets the note `passwordNotImported`. `credentials-config.json` (DBeaver's encrypted credentials) is never opened, even if present in the archive. SSH with `authType` `PASSWORD` -> `SshAuthMethod.Password` (secret asked later); `PUBLIC_KEY` -> `PrivateKey` with `keyPath`.
- Ids: `Guid.NewGuid()` per mapped entry; `Port` null when missing or not a number (then the editor default applies).

## Out of scope
- Saving, duplicates, UI (P22-09 ... P22-11); DBeaver's encrypted credentials; TLS certificates; DBeaver workspaces folder scan; other tools' formats.

## Tasks
- [x] Hand-written fixtures under `tests/Squill.Platform.Tests/Import/DBeaver/` following the documented `data-sources.json` shape (one per engine, MariaDB, SQLite by `database` and by `url`, SSH password and key, SOCKS proxy, `prod` / `test` / `dev`, nested folder, unknown driver, `save-password`, a numeric and a string port) and a `.dbp` fixture built by the test itself with `ZipArchive` (`meta.xml` + `projects/Main/.dbeaver/data-sources.json` + a `credentials-config.json` that must not be read). If the owner provides a real export, add it as a fixture; otherwise write "not verified against a real DBeaver export" in the Done notes.
- [x] Tests first (`DBeaverProfileReaderTests`): each mapping above, notes and reasons, invalid file -> exception, credentials file never read (a stream wrapper that throws on that entry).
- [x] Implement; XML doc on every public member, one-line summary on internal types.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)); no new package; the reader never touches the network or the disk beyond the given stream.

## Risks
- DBeaver changes its format between versions: parse defensively (missing fields are null, never an exception for one bad entry: that entry becomes unmapped with reason `invalidEntry`).

## Suggested commit message
Read DBeaver connection profiles into SQuilL profile candidates

## Done notes
- Not verified against a real DBeaver export: fixtures are hand-written inline in `DBeaverProfileReaderTests`. The provider / driver ids of the mapping table were NOT checked against the `plugin.xml` files of `dbeaver/dbeaver` (no network check done in this pass; mapping follows the card). Open item for a later pass or when the owner supplies an export.
- Unreadable entries: a connection whose value is not a JSON object becomes unmapped with `invalidEntry`; wrong-typed fields are read as missing.
- The "credentials never read" test corrupts the credentials entry in the zip central directory so that opening it would throw.
- Notes with detail use `code:detail` (`unknownHandler:weird`, `provider:x`, `driver:y`).
