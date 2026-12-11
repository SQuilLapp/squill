# P22-09 - Presentation: the DBeaver import flow

Status: done
Depends on: P22-08

## Goal
Let the user pick a DBeaver export, see what will be created, untick entries, and create the SQuilL connections, with a report of what could not be mapped.

Exists today (checked in the code):
- `src/Squill.Presentation/Connections/ConnectionListViewModel.cs`: `ConnectionListViewModel(IProfileStore store, ProviderRegistry providers, IDialogService dialogs)`, commands `LoadCommand`, `NewCommand`, `EditCommand`, `DeleteCommand`, `Profiles`, `Groups`.
- `IProfileStore.SaveAsync(ConnectionProfile profile, string? password, string? sshSecret, CancellationToken ct)` (`null` keeps the stored secret; nothing stored for a new id), `ListAsync(ct)`.
- `src/Squill.Presentation/IDialogService.cs`: `PickOpenFileAsync(string title, IReadOnlyList<string> extensions)` (extensions without the dot), new methods are added as default interface methods (the default cancels). Heads: `WinUiDialogService`, `AvaloniaDialogService`.
- `src/Squill.Presentation/Home/HomeViewModel.cs` exposes `NewConnectionCommand`; palette actions are registered by the heads (`Head("app.newConnection", ...)`).
- P22-08: `DBeaverProfileReader.Read(stream, fileName)`, `DBeaverImportEntry`, `DBeaverImportCodes`, `DBeaverImportException`.

## Design decisions (final)
- New `src/Squill.Presentation/Connections/DBeaverImportViewModel.cs`: built from the entries; `Rows` (one `DBeaverImportRowViewModel` per entry: `Name`, engine name, `Host:Port/Database` or the file path, `IsSelected`, `Status` text, `Notes` text), `SelectedCount`, `ImportCommand`, `CancelCommand`, `Result` text after import.
- Status per row: **ready** (selected by default); **unmapped** (reason text, cannot be selected); **already exists** when a stored profile has the same dialect, host, port, database and file path (case-insensitive host) - not selected by default but selectable (it creates a second profile with ` (DBeaver)` appended to the name).
- Import saves each selected profile with `SaveAsync(profile, null, null, ct)`: no secret is written; profiles keep `PasswordSource.Ask` from the reader. After import the list reloads (`LoadAsync`) and `Result` says how many were created and how many were skipped.
- Entry point: `ConnectionListViewModel.ImportDBeaverCommand`: `PickOpenFileAsync(UiText "connections.importDBeaver.pick", ["dbp", "json"])`, read the file (`File.OpenRead`), on `DBeaverImportException` show `ShowErrorAsync` with UiText, else `IDialogService.ShowDBeaverImportAsync(DBeaverImportViewModel vm)` (new default method returning `ValueTask`, default does nothing). An empty result shows `connections.importDBeaver.empty`.
- UiText: every code of `DBeaverImportCodes` gets a key `connections.importDBeaver.code.<code>`; plus title, pick title, column headers, statuses, `Import`, result text with `FormatPlural`.
- Nothing leaves the machine; the chosen file is only read.

## Out of scope
- The heads' window and menu (P22-10, P22-11).

## Tasks
- [x] Tests first in `tests/Squill.Presentation.Tests/Connections/DBeaverImportViewModelTests.cs` with an in-memory profile store and a fake dialog service: rows and default selection, duplicate detection and the renamed copy, unmapped rows cannot be selected, import saves only selected profiles with no secrets (`SaveAsync` received `null, null`), list reloaded, result text, invalid file -> error dialog, cancel on the picker -> nothing.
- [x] Implement; catalog parity, used-keys and string scanner tests green.
- [x] Recipe 2 acceptance.

## Acceptance criteria
- Recipe 2 acceptance ([phase 21 recipe](../phase-21/recipe.md)).

## Risks
- A large DBeaver workspace (hundreds of connections): building rows is linear; no per-row store call (load the stored list once).

## Suggested commit message
Add the DBeaver connection import view-model with a preview and a report

## Done notes
- Caveat from P22-08: the reader was built from hand-written fixtures, not a real DBeaver export; this card's tests (`DBeaverImportViewModelTests`) also use hand-written data. Not verified against a real DBeaver export.
- `DBeaverImportCodes` gained `Provider`, `Driver` and `All`; the note texts are catalog keys `connections.importDBeaver.code.<code>` (a note is `code` or `code:detail`, the detail is `{0}`). `EnforcementTests.DynamicKeyPrefixes` lists the prefix; two literals are in `ignored-literals.txt`.
- `IDialogService.ShowDBeaverImportAsync` is a default method (does nothing) until P22-10 / P22-11. `DBeaverImportViewModel.CloseRequested` is raised by `CancelCommand`; the heads close their window on it.
- An unmapped row ignores `IsSelected` (`CanSelect` false). After the import the imported rows are unticked so the import cannot run twice.
- Recipe 2 acceptance: build -warnaserror 0 warnings, `dotnet test` green (Presentation 2179 passed, 0 failed); no head code changed, so no AOT publish.
