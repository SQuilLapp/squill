# P25-12 - Presentation: what the views show for a lost session, and the resilience settings

Status: todo
Depends on: P25-10, P25-11

## Goal
Give both heads ready-made view-model properties for the lost / reconnecting state and for the new settings, so P25-13 (WinUI) and P25-14 (Avalonia) only bind.

## Design decisions (final)
- `QueryTabViewModel` (and `TableDesignerViewModel`, `DiagramTabViewModel`, `SessionsMonitorViewModel`, `SecurityViewModel` through one shared `SessionBannerViewModel` they each expose as `ConnectionBanner`): `IsVisible` (session `Lost` or `Reconnecting`), `Text` (`session.lost.message` with the reason, or `session.reconnecting`), `CanReconnect`, `ReconnectCommand` (P25-09), `IsBusy` while reconnecting. After a successful reconnect the banner shows `session.reconnected` for 10 seconds (fake-clock tested), then hides.
- `ExplorerNode.ConnectionState` on connection and database nodes (`Connected`, `Lost`, `Reconnecting`); the explorer context menu of a lost connection node gets `Reconnect` first.
- `WorkspaceViewModel.StatusConnectionText`: `ChromeFormat.Connection(profile)` plus ` · ` + `session.lost.short` / `session.reconnecting.short` when not connected; `StatusConnectionIsLost` for the colour. The status bars stop reading `Connection.ServerVersion` themselves and read `WorkspaceViewModel.ShownServerVersion` (string, empty when none), a single safe place (P25-01 already made the value safe; this removes the head-side driver access).
- Settings view-model (`SettingsViewModel`, Advanced page): `ConnectionKeepAliveSeconds` (0 ... 3600), `ConnectionIdleCheckMinutes` (0 ... 120), `ReconnectAutomatically`; connection editor (`ConnectionEditorViewModel`, the existing timeouts section): `KeepAliveSeconds` with an empty value meaning "application default".
- Texts (both catalogs): `session.reconnecting.short` EN "Reconnecting" FR "Reconnexion", `settings.connections.title` EN "Connections" FR "Connexions", `settings.keepAlive` EN "Keep-alive (seconds, 0 = off)" FR "Maintien de connexion (secondes, 0 = désactivé)", `settings.keepAlive.help` EN "Sends a small packet on idle connections and SSH tunnels so firewalls and proxies do not close them. MySQL's own wait_timeout still applies." FR "Envoie un petit paquet sur les connexions et tunnels SSH inactifs pour que pare-feu et proxys ne les ferment pas. Le wait_timeout de MySQL s'applique toujours.", `settings.idleCheck` EN "Check idle connections before use after (minutes, 0 = never)" FR "Vérifier les connexions inactives avant usage après (minutes, 0 = jamais)", `settings.reconnectAutomatically` EN "Reconnect automatically when a connection was lost" FR "Reconnecter automatiquement une connexion perdue", `connections.keepAlive` EN "Keep-alive (seconds)" FR "Maintien de connexion (secondes)", `connections.keepAlive.default` EN "Application default ({0} s)" FR "Valeur de l'application ({0} s)".

## Out of scope
- XAML / Avalonia views (P25-13, P25-14).

## Tasks
- [ ] Tests first: banner visibility and texts through `Connected -> Lost -> Reconnecting -> Connected`, the 10-second reconnected message, `ReconnectCommand` disabled while reconnecting; explorer node states and menu order; status text; `ShownServerVersion` never touches the connection after open (a `FlakyConnection` whose `ServerVersion` getter throws after `Lose()` is the guard); settings round trip and clamping; connection editor empty keep-alive saves `null`. See them fail.
- [ ] Implement; catalog parity and used keys.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, `rtk bypass dotnet test --solution Squill.slnx -c Release` green.

## Suggested commit message
Expose the lost-connection banner, explorer state, status text and resilience settings to the views
