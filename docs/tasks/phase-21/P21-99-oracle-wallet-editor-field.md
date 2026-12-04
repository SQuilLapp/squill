# P21-99 - Oracle: wallet folder in the connection editors

Status: done
Depends on: P21-08

## Goal
`ConnectionProfile.WalletPath` (the `TNS_ADMIN` folder with `cwallet.sso`) exists and is honoured by the bridge and the `sqlplus` terminal (P21-08), but neither connection editor can set it.

## Design decisions (final)
- A text field with a folder picker in both editors, shown only for Oracle, bound to `ConnectionEditorViewModel.WalletPath`; a one-line hint that `Require` and `VerifyFull` still need a certificate the wallet or the system store trusts.
- All texts through `UiText`, both catalogs.

## Out of scope
- Auto-login wallets for the password (the user still types it unless the wallet stores it).

## Tasks
- [x] WinUI editor field, then the Avalonia twin; view-model tests already cover the round trip.
- [x] Head checks of recipe 3 (AOT publish, drive on the published exe, dark and light captures).

## Acceptance criteria
- Recipe 2 and recipe 3.

## Suggested commit message
Add the Oracle wallet folder to the connection editors

## Outcome
- Premise checked: the view model already had WalletPath and saved it for Oracle only, but no test covered the round trip and there was no folder picker (IDialogService only had a file picker). Added IDialogService.PickFolderAsync (WinUI FolderPicker, Avalonia OpenFolderPickerAsync), ConnectionEditorViewModel.SupportsWallet and BrowseWalletCommand, the three connections.wallet* / connections.pickWallet texts (EN, FR), and the field (text box, Browse, hint) in the Advanced section of both editors, visible for Oracle only. Test: Wallet_OracleOnly_BrowseFillsAndSaveKeepsIt.
- AOT: ng/check-aot-warnings.ps1 OK for WinUI and Avalonia (baseline only). Driven on the republished exes: WinUI dark/English and Avalonia light/French show the field, Browse button and hint under Advanced with Oracle selected. Not driven: WinUI light/French, Avalonia dark/English, the native folder dialog itself, a real Oracle connection with a wallet (no Oracle container run).
