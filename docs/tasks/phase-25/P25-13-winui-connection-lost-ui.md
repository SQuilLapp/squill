# P25-13 - WinUI: connection-lost banner, Reconnect, explorer and status bar state, resilience settings

Status: todo
Depends on: P25-12, P25-03

## Goal
Show the lost / reconnecting state of a session in the WinUI head and offer Reconnect where the user is, and add the three settings and the profile keep-alive field.

## Design decisions (final)
- Banner: an `InfoBar` (severity Warning, Error while lost with an open transaction message) at the top of the query tab, designer, diagram, monitor and security views, bound to `ConnectionBanner` (P25-12), with a `Reconnect` action button and a progress ring while reconnecting. Not closable while lost.
- Explorer: the connection node's dot uses `SquillDangerBrush` while lost, `SquillWarningBrush` while reconnecting (today: the green dot of a connected node); tooltip = banner text; context menu shows `Reconnect` first on a lost node.
- Status bar: `StatusBar.cs:218-220` reads `WorkspaceViewModel.StatusConnectionText` / `ShownServerVersion` (no `Connection.ServerVersion` call left in the head: grep), the connection segment uses the danger colour while lost.
- Settings window, Advanced page: a "Connections" group with the two number boxes and the toggle. Connection editor, timeouts section: the keep-alive number box with the placeholder `connections.keepAlive.default`.
- No `ItemsSource` on code-built menus (P20-27 trap), no `Application.Current.Resources[...]` brush lookup (`ThemeLookupScanTests`).

## Out of scope
- Avalonia (P25-14).

## Tasks
- [ ] Tests first in `tests/Squill.App.WinUI.Tests` (source scans as the existing ones): no `Connection.ServerVersion` in the head; every session view hosts the banner; the explorer menu builder adds `Reconnect` for a lost node. See them fail.
- [ ] Implement.
- [ ] Drive (recipe 3 of the [phase 21 recipe](../phase-21/recipe.md)) on the published exe with a scratch data dir and container PostgreSQL and MySQL profiles: (1) connect, kill the session server-side, click Run: banner shown, explorer dot red, status bar "Connection lost", app alive; click `Reconnect` in the banner: banner shows "Reconnected...", run again: works; (2) with automatic reconnect on and the idle check set to 1 minute: connect, wait 70 s, kill, run `select 1`: it just works (no banner but the 10 s reconnected note); (3) manual transaction with an `UPDATE`, kill, run: banner with the rolled-back transaction message, Disconnect closes without asking; (4) Settings and connection editor fields saved and reloaded. Captures dark French and light English, read every PNG.
- [ ] Close everything started.

## Acceptance criteria
- `rtk dotnet build Squill.Windows.slnx -c Release -warnaserror` 0 warnings, tests green, `rtk pwsh eng/check-aot-warnings.ps1 -Head WinUI` baseline only, the four drive steps recorded (or `not driven (<why>)`).

## Suggested commit message
WinUI: show lost connections, reconnect from the banner or the explorer, and edit the keep-alive settings
