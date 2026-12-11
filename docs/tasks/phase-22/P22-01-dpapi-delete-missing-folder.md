# P22-01 - Platform: deleting a secret when the secrets folder does not exist

Status: todo
Depends on: none

## Goal
Bug noted by the owner in `docs/ideas.md` (2026-12-02, found while driving P21-77): `DpapiSecretStore.DeleteAsync` throws `DirectoryNotFoundException` when `<SQUILL_DATA_DIR>/secrets` does not exist, so saving a connection edit in the connection editor crashes the app with an unhandled exception. A missing folder means "nothing to delete".

Exists today (checked in the code at `14f14d9`):
- `src/Squill.Platform/Secrets/DpapiSecretStore.cs`: `SetAsync` creates the folder (`Directory.CreateDirectory`), `GetAsync` returns `null` when the file is missing, `DeleteAsync` calls `File.Delete(PathOf(key))` directly. `File.Delete` is silent for a missing file but throws `DirectoryNotFoundException` for a missing directory.
- `JsonProfileStore.SaveAsync(profile, password, sshSecret, ct)` (`src/Squill.Platform/Profiles/JsonProfileStore.cs`) deletes a secret when it is given `""`; `DeleteAsync(Guid)` deletes all five secrets of a profile (`SecretKeys.ProfilePassword`, `SshSecret`, `TlsKeyPassphrase`, `ProxySecret`, `PasswordCommandTrust`). Both reach `DpapiSecretStore.DeleteAsync` on a fresh data folder.
- Tests: `tests/Squill.Platform.Tests/DpapiSecretStoreTests.cs` (Windows-only tests).
- The other stores (`InMemorySecretStore`, libsecret, Keychain) have no folder.

## Design decisions (final)
- `DeleteAsync` returns without doing anything when `_directory` does not exist (`Directory.Exists`), then deletes the file as today. No other behaviour changes; the store never creates the folder on a delete.
- Fix the root cause in the store only; callers (`JsonProfileStore`, the editor) stay unchanged.

## Out of scope
- Any change to libsecret / Keychain stores, the profile store or the editor.
- The possible WinUI native crash of P22-02 (separate card).

## Tasks
- [ ] Test first in `DpapiSecretStoreTests.cs`: a store on a folder path that does not exist (`Path.Combine(<temp>, Guid.NewGuid().ToString("N"))`), `DeleteAsync("k", ct)` completes without exception and the folder still does not exist. See it fail with `DirectoryNotFoundException`.
- [ ] Second test: `JsonProfileStoreTests` (`tests/Squill.Platform.Tests/JsonProfileStoreTests.cs`), on a fresh data folder with a `DpapiSecretStore` (Windows-gated like the other DPAPI tests): `SaveAsync(profile, "", "", ct)` then `DeleteAsync(profile.Id, ct)` do not throw.
- [ ] Fix `DeleteAsync`.
- [ ] Remove the "Bug: `DpapiSecretStore.DeleteAsync` crash" entry from `docs/ideas.md`; one `CHANGELOG.md` line under the unreleased section (fixed: saving a connection on a fresh install no longer crashes).
- [ ] Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)).

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings; `rtk bypass dotnet test --solution Squill.slnx -c Release` green; both new tests fail before the fix.
- `docs/ideas.md` no longer lists the bug.

## Risks
- None: one guard in one method.

## Suggested commit message
Treat a missing secrets folder as nothing to delete in the DPAPI secret store
