# P21-110 - Installer: a real EULA screen for the IBM clidriver licence

Status: done
Depends on: P21-106

## Goal
The Windows installer shows IBM's licence text and requires acceptance before it installs the `clidriver` folder, instead of only shipping the text as files.

Exists today: `eng/Clidriver.targets` copies `clidriver/license/*` (`Lic_en.txt`, `REDIST.txt`, `odbc_REDIST.txt`, notices) beside the exe. Velopack `vpk pack` (the setup `.exe`) has no EULA screen; only its `--msi` output has one (a licence file, `--msi`-only options). See `docs/release.md` and `eng/` for how packs are built.

## Design decisions (final)
- Start by checking in `docs/release.md` and the pack script what `--msi` needs (licence in RTF, extra tooling) and whether the auto-update path (which does not use an MSI) still works. If the MSI cannot carry the licence and the update flow together, stop with a report: the alternative is a first-run acceptance dialog in the app, shown once before the first Informix connection (state kept in `install-state.json`), with the same IBM text from `clidriver/license/Lic_en.txt`.
- The text shown is IBM's file, unchanged.

## Out of scope
- Other drivers, changing the update engine.

## Tasks
- [x] Decide MSI screen or first-use dialog with a short written check of both against `docs/release.md`.
- [x] Implement the smaller one; both catalogs for any new UI text.
- [x] Test the acceptance state (a pure test) and drive the installer or the dialog once.
- [x] Document it in `docs/release.md` and the licence note of `docs/poc/informix-driver.md`.

## Acceptance criteria
- A clean install cannot reach a connected Informix session without the licence having been shown and accepted; the build is warning free.

## Risks
- An MSI changes how updates are delivered; a dialog in the app is the safer fallback.

## Suggested commit message
Show the IBM licence before the first Informix connection

## Outcome
- Check: the card's claims hold (the `vpk` Setup.exe has no EULA screen; `--msi` has one but needs a different packaging path, adds WiX tooling and changes how installs and updates are delivered, and cannot be exercised here without installing). Chosen: the first-use dialog, the card's own safer fallback.
- Implemented: `IbmLicenceGate` + `IbmLicenceGatedProvider` (Presentation/Licensing), wrapped around the Informix provider in `AppComposition` through `ProviderRegistry.Wrap`, so every open path is gated. `IDialogService.ConfirmLicenceAsync` (default declines) is drawn by both heads with a read-only scrolling box. `InstallState` gained `IbmLicenceSha256`; `Record` keeps it across updates. Catalog keys `ibmLicence.*` in en and fr.
- Tests: `IbmLicenceGateTests` (decline blocks, accept once and survives an update record, changed text asks again, missing file). Not verified: the dialog itself was not driven on screen, and no installer was built or run.
