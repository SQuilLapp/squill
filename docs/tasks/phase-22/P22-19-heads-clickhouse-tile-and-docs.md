# P22-19 - ClickHouse in both heads: editor tile, icon, drive and docs

Status: done
Depends on: P22-17b, P22-17c, P22-18

## Goal
Show ClickHouse in the connection editor of both heads with its own tile and icon, drive it on the published exes against a container, and write the docs.

Exists today (checked in the code):
- WinUI: `src/Squill.App.WinUI/Views/ConnectionEditorFormat.cs` (`Engines` array, `Badge()`, `EngineName()`), `Styles/EngineIcons.xaml` (`EngineIcon<X>Style`), `Views/ExplorerGlyphs.cs` (~84). P22-17a added the minimum WinUI entries (`EngineName` "ClickHouse", badge "CH" borrowing the Informix badge style; no Avalonia tile).
- Avalonia: `src/Squill.App.Avalonia/Views/ConnectionEditorWindow.axaml` (~106, tile buttons such as `TileInformix`) and `.axaml.cs` (~144, tile array), `Styles/EngineIcons.axaml` (`Engine<X>Size`, `Engine<X>0Geometry`, `Engine<X>0Fill`, looked up by `Dialect.ToString()` in `Controls/EngineIcon.cs`).
- Tests: `ConnectionEditorFormatTests`, `EngineIconTests`, `LayoutOverlapTests`.
- Packaging: the ClickHouse driver is plain managed code (no native file), so nothing to copy at publish.

## Design decisions (final)
- Tile label `ClickHouse`, icon: a simple geometry of vertical bars in the ClickHouse yellow (`#FFCC01`) drawn from scratch (no logo file copied), same size rules as the other engine icons; dark and light variants follow the existing icon pattern.
- The connection editor shows the read-only note under the tile when ClickHouse is chosen (`connections.clickhouseHint`, both catalogs): "Read-only: no transactions and no grid editing".

## Out of scope
- New behaviour (all in P22-15, P22-16, P22-17a ... P22-17c and P22-18).

## Tasks
- [x] Tests first: tile and icon tests per head (the enum-loop tests now check a real entry, not the borrowed one), hint key in both catalogs.
- [x] Implement both heads (WinUI first, then Avalonia, in this one card: the change is a tile, an icon and a hint).
- [x] Publish both heads (`eng/check-aot-warnings.ps1 -Head WinUI` and `-Head Avalonia`: baseline warnings only; the `ClickHouse.Client` keys are already in the baseline since P22-17a), start a ClickHouse container (`rtk pwsh eng/run-docker-tests.ps1 -Engine clickhouse -Keep` if `-Keep` supports it, else a `podman run` with the image pinned in P22-15), drive on each published exe: create the connection, explorer lists tables, run a select, the grid is read-only with its reason, the `Manual` transaction mode is unavailable, the designer is refused with its message. Captures dark / French (WinUI) and light / English (Avalonia); read every PNG.
- [x] Docs: README engines line and a short ClickHouse paragraph (read-only), `docs/architecture.md` driver paragraph, `CHANGELOG.md` line, `docs/ideas.md` (ClickHouse built; DB2 next; Snowflake / BigQuery wait for an account).
- [x] Recipe 2 and 3 acceptance for both heads; close the apps and the container.

## Acceptance criteria
- Recipe 2, 3 and 4 acceptance ([phase 21 recipe](../phase-21/recipe.md)); docs written.

## Risks
- AOT: the package was measured only in a probe; if the head publish shows new IL2xxx / IL3xxx from SQuilL code, stop and report.

## Suggested commit message
Show ClickHouse in the connection editors of both heads and document it

## Done notes

- Built: tile, icon (own yellow bars) and hint `connections.clickhouseHint` (EN/FR) in both heads; the WinUI badge no longer borrows Informix; `ignored-literals.txt` got the product name `ClickHouse`. Build -warnaserror of both solutions 0 warnings; all tests green.
- AOT: `eng/check-aot-warnings.ps1 -Head WinUI` and `-Head Avalonia`: only baseline warnings.
- Driven on the published exes against `clickhouse-server:26.11` (Podman, port 18123, stopped and removed afterwards). WinUI, dark / French: create connection, tile + hint, test, save, connect, explorer (people table, properties panel with 3 columns), select, grid with the read-only banner, designer refused with its message. Avalonia, light / English: same, plus both transaction radio buttons are disabled (Manual unavailable, Auto-commit selected). Captures read.
- WinUI: clicking `Manuel` leaves `Auto-commit` selected; the refusal text (`tx.unsupported`) was not seen on screen (not verified). Avalonia: Manual not clickable (disabled).
- Seen, not fixed: the refusal dialog of the designer is titled `New table` / `Nouvelle table`; a `Date` before 1970 is clamped by ClickHouse itself.
- Not driven: the Avalonia designer dialog and the properties panel were seen only by their text; no grid edit attempt (the grid shows the read-only banner).
