# P25-11 - Data and Platform: keep-alive on database connections and tunnels

Status: todo
Depends on: P25-01

## Goal
Most idle drops are NAT, firewall or proxy tables forgetting a silent TCP flow, and SSH servers or bastions dropping a silent tunnel ([investigation](investigation.md) section 1). Nothing SQuilL opens sends anything while idle. Turn keep-alive on by default, per engine where the driver supports it, with one setting.

## Design decisions (final)
- New `ConnectionProfile.KeepAliveSeconds` (`int?`, `null` = application default; `0` = off; range 0 ... 3600, checked by `ValidateOptions` with a new `CoreMessageCodes` entry). New `AppSettings.ConnectionKeepAliveSeconds` (default **60**, clamped 0 ... 3600). `SessionManager.OpenAsync` / `ReconnectAsync` put the effective value into the profile passed to the provider (`profile.KeepAliveSeconds ?? settings`).
- PostgreSQL (Npgsql 10.0.3): `KeepAlive = n` (Npgsql sends a keepalive query on an idle connection every n seconds; resets server-side `idle_session_timeout` and NAT timers alike) and `TcpKeepAlive = true`. Check both keywords exist in 10.0.3 with a unit test on `BuildConnectionString`; if `KeepAlive` is gone, use `TcpKeepAliveTime` / `TcpKeepAliveInterval` and say so in the Done notes.
- MySQL / MariaDB (MySqlConnector 2.6.2): `Keepalive = n` (TCP keepalive). It does **not** reset `wait_timeout` (server-side idle timeout): that case is covered by P25-10's idle check. Documented in the setting's help text.
- SQL Server (SqlClient 7.1.2): the driver already turns TCP keepalive on (30 s on Windows); no keyword. Keep `ConnectRetryCount` default. Nothing to change; a comment in the provider says so.
- ClickHouse: HTTP, one request per call: nothing.
- SSH tunnel: `SshClient.KeepAliveInterval = TimeSpan.FromSeconds(n)` (SSH.NET 2026.0.0) when `n > 0`, set before `ConnectAsync` in `SshNetTunnelFactory.cs:52`; `ISshTunnelFactory.OpenAsync` gains a `keepAlive` argument (`TimeSpan?`).
- Proxy forwarder (`ProxyTunnelFactory`, no SSH): set `SocketOptionName.KeepAlive` and `TcpKeepAliveTime` = n on both sockets it opens.
- Oracle (bridge) and Informix: not changed (Oracle's `SQLNET.EXPIRE_TIME` is a server / sqlnet.ora setting; Informix ODBC has no keyword checked here). Listed as not covered in the docs line.
- No keep-alive query is sent by SQuilL itself (no timer per session): the drivers do it.

## Out of scope
- The Settings and connection editor UI (P25-12, P25-13). Liveness check before use (P25-10).

## Tasks
- [ ] Tests first: `PostgresConnectionStringTests` / `MySqlConnectionStringTests`: the keywords appear with the value, are absent for 0; `ConnectionProfile.ValidateOptions` rejects -1 and 3601; `AppSettings.Clamp`; profile JSON round trip (source-generated context) with and without the field; `SshNetTunnelFactory` sets `KeepAliveInterval` (test through a seam that exposes the built `SshClient` settings, no network); `SessionManager` passes the effective value (profile wins over settings, null takes settings). Container test (`-Engine postgres`): with `KeepAlive = 2` and the server's `idle_session_timeout = 5s` (set for the test role), a connection idle for 8 s still runs a statement; without keep-alive it is dropped (documents the behaviour). See them fail.
- [ ] Implement.
- [ ] `rtk pwsh eng/run-docker-tests.ps1 -Engine postgres`, `-Engine mysql`, `-Engine ssh`, `-Engine proxy`.

## Acceptance criteria
- `rtk dotnet build Squill.slnx -c Release -warnaserror` 0 warnings, tests green, container runs green, AOT check baseline only (`rtk pwsh eng/check-aot-warnings.ps1 -Head Avalonia`).

## Suggested commit message
Turn on driver and SSH keep-alive for every connection, 60 seconds by default
