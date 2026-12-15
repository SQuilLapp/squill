# P25-14 - Avalonia: connection-lost banner, Reconnect, explorer and status bar state, resilience settings; README and changelog

Status: todo
Depends on: P25-13, P25-04

## Goal
The Avalonia twin of P25-13, and the user documentation of the phase.

## Design decisions (final)
- Same behaviour and texts as P25-13. Banner: a `Border` with the warning / danger tokens and a `Reconnect` button (Avalonia has no `InfoBar`; reuse the existing notice style of the query tab if there is one). `StatusBar.axaml.cs:145` reads `ShownServerVersion` / `StatusConnectionText` (no `Connection.ServerVersion` in the head: grep).
- Popups are invisible to the capture tools (P20-19): the explorer context menu is checked through the view-model.
- Docs: README section "Lost connections" (what happens on a drop, Reconnect, automatic reconnect and what is retried, keep-alive per engine and what it does not cover: MySQL `wait_timeout`, Oracle, Informix); `CHANGELOG.md` lines under the unreleased section; `docs/verification/connection-resilience.md` with the owner's manual checklist (real idle period of 30+ minutes over a VPN or SSH tunnel, laptop sleep, server restart), modelled on `docs/verification/transactions.md`.

## Tasks
- [ ] Tests first in `tests/Squill.App.Avalonia.Tests` (same scans as P25-13). See them fail.
- [ ] Implement.
- [ ] Drive the four steps of P25-13 on the published Avalonia exe (`-o` scratch folder, DPI 1.5: logical coordinates or `-Name`), captures dark French and light English, read every PNG.
- [ ] Docs as above.
- [ ] Close everything started.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, `rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia` baseline only, drive recorded, README / CHANGELOG / verification checklist written.

## Suggested commit message
Avalonia: show lost connections and reconnect; document connection resilience
