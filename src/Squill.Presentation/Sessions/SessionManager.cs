using System.Collections.ObjectModel;
using Squill.Core;
using Squill.Data;
using Squill.Platform.Profiles;
using Squill.Platform.Proxy;
using Squill.Platform.Secrets;
using Squill.Platform.Ssh;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Sessions;

/// <summary>Opens profiles into <see cref="ConnectionSession"/>s and tracks the open ones.</summary>
/// <param name="providers">Resolves the provider of each profile's dialect.</param>
/// <param name="store">Source of the database password and the SSH secret.</param>
/// <param name="tunnels">Opens the SSH tunnel of profiles that need one.</param>
/// <param name="sshHostKeyPrompt">Asks whether to trust a host key seen for the first time; <see langword="null"/> refuses every unknown key.</param>
/// <param name="dialogs">Asks for the password of an "ask" profile and confirms a password command; <see langword="null"/> cancels both.</param>
/// <param name="commandRunner">Runs password commands; <see langword="null"/> uses <see cref="PasswordCommandRunner"/>.</param>
/// <param name="proxies">Opens the forwarder of profiles that go through a proxy without an SSH tunnel; <see langword="null"/> uses <see cref="ProxyTunnelFactory"/>.</param>
public sealed class SessionManager(ProviderRegistry providers, IProfileStore store, ISshTunnelFactory tunnels, SshHostKeyPrompt? sshHostKeyPrompt = null, IProxyTunnelFactory? proxies = null, IDialogService? dialogs = null, IPasswordCommandRunner? commandRunner = null)
{
    /// <summary>Gets the open sessions.</summary>
    public ObservableCollection<ConnectionSession> Sessions { get; } = [];

    /// <summary>Opens the tunnel (when configured), the connection and reads the schema.</summary>
    /// <param name="profile">Profile to open.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The new session, already added to <see cref="Sessions"/>.</returns>
    public async ValueTask<ConnectionSession> OpenAsync(ConnectionProfile profile, CancellationToken ct)
    {
        var provider = providers.Get(profile.Dialect);
        var password = await ResolvePasswordAsync(profile, ct);
        if (!string.IsNullOrEmpty(profile.TlsClientKeyFile))
            profile = profile with { TlsKeyPassphrase = await store.GetTlsKeyPassphraseAsync(profile.Id, ct) };
        ISshTunnel? tunnel = null;
        IDatabaseConnection? connection = null;
        try
        {
            var effective = profile;
            if (profile.Ssh is not null || profile.Proxy is not null)
            {
                var proxySecret = profile.Proxy is null ? null : await store.GetProxySecretAsync(profile.Id, ct);
                if (profile.Ssh is { } ssh)
                {
                    var secret = await store.GetSshSecretAsync(profile.Id, ct);
                    tunnel = profile.Proxy is { } viaProxy
                        ? await tunnels.OpenAsync(ssh, secret, viaProxy, proxySecret, profile.Host ?? "", profile.Port ?? 0, sshHostKeyPrompt, ct)
                        : await tunnels.OpenAsync(ssh, secret, profile.Host ?? "", profile.Port ?? 0, sshHostKeyPrompt, ct);
                }
                else
                {
                    tunnel = await (proxies ?? new ProxyTunnelFactory()).OpenAsync(profile.Proxy!, proxySecret, profile.Host ?? "", profile.Port ?? 0, ct);
                }
                effective = profile with { Host = "127.0.0.1", Port = tunnel.LocalPort, TlsServerName = profile.TlsServerName ?? profile.Host }; // VerifyFull keeps checking the real host name
            }
            connection = await provider.OpenAsync(effective, password, ct);
            var schema = await connection.ReadSchemaAsync(ct);
            IReadOnlyList<string> databases;
            try
            {
                databases = await connection.ListDatabasesAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                databases = []; // The listing is a convenience (no privilege, old server): the session still works.
            }
            ConnectionSession? self = null;
            var session = new ConnectionSession(profile, connection, schema, tunnel)
            {
                Databases = databases,
                DatabaseOpener = (name, token) => OpenDerivedAsync(provider, self!, effective, password, name, token),
            };
            self = session;
            Sessions.Add(session);
            return session;
        }
        catch (SshHostKeyRejectedException)
        {
            throw new OperationCanceledException(ct); // declining the key is the user cancelling: no error banner
        }
        catch (SshHostKeyChangedException ex)
        {
            throw new InvalidOperationException(
                UiText.Format("ssh.hostkey.changed", ex.Request.Host, ex.Request.Port, ex.StoredFingerprint ?? "?", ex.Request.Fingerprint, ex.Location), ex);
        }
        catch
        {
            if (connection is not null)
                await connection.DisposeAsync();
            if (tunnel is not null)
                await tunnel.DisposeAsync();
            throw;
        }
    }

    /// <summary>Gets the database password of a profile the way <see cref="OpenAsync"/> does: stored, asked or from the password command.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The password, or <see langword="null"/> when none is stored.</returns>
    /// <exception cref="OperationCanceledException">The user cancelled the prompt or the command confirmation.</exception>
    public async ValueTask<string?> ResolvePasswordAsync(ConnectionProfile profile, CancellationToken ct)
    {
        switch (profile.PasswordSource)
        {
            case PasswordSource.Ask:
                var asked = dialogs is null ? null : await dialogs.PromptPasswordAsync(profile.Name);
                return asked ?? throw new OperationCanceledException(ct); // cancelling the prompt is the user cancelling: no error banner
            case PasswordSource.Command:
                var command = profile.PasswordCommand ?? "";
                if (!await store.IsCommandTrustedAsync(profile.Id, command, ct))
                {
                    if (dialogs is null || !await dialogs.ConfirmAsync(UiText.Get("password.command.confirm.title"), UiText.Format("password.command.confirm", profile.Name, command)))
                        throw new OperationCanceledException(ct);
                    await store.TrustCommandAsync(profile.Id, command, ct);
                }

                try
                {
                    return await (commandRunner ?? new PasswordCommandRunner()).RunAsync(command, ct);
                }
                catch (PasswordCommandException ex)
                {
                    throw new InvalidOperationException(UiText.Format("password.command.failed", ex.Failure.ToString(), ex.Detail ?? "", ex.StandardError ?? ""));
                }
            default:
                return await store.GetPasswordAsync(profile.Id, ct);
        }
    }

    private static async ValueTask<ConnectionSession> OpenDerivedAsync(
        IDatabaseProvider provider, ConnectionSession parent, ConnectionProfile effective, string? password, string database, CancellationToken ct)
    {
        var connection = await provider.OpenAsync(effective with { Database = database }, password, ct);
        try
        {
            var schema = await connection.ReadSchemaAsync(ct);
            return new ConnectionSession(parent.Profile with { Database = database }, connection, schema, null) { Parent = parent };
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Removes the session and disposes its connection, then its tunnel.</summary>
    /// <param name="session">Session to close.</param>
    public async ValueTask CloseAsync(ConnectionSession session)
    {
        Sessions.Remove(session);
        await session.DisposeAsync();
    }
}
