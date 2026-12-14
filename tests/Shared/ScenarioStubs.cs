using Squill.Core;
using Squill.Presentation.Sessions;
using Squill.Platform.Profiles;
using Squill.Platform.Settings;
using Squill.Platform.Ssh;

namespace Squill.Data.Tests.Scenarios;

/// <summary>Settings store that always returns the defaults and saves nothing.</summary>
internal sealed class ScenarioSettings : ISettingsStore
{
    public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(AppSettings.Default);

    public ValueTask SaveAsync(AppSettings settings, CancellationToken ct) => ValueTask.CompletedTask;
}

/// <summary>Profile store with no profiles that hands back one fixed password.</summary>
internal sealed class ScenarioProfileStore(string? password) : IProfileStore
{
    public ValueTask<IReadOnlyList<ConnectionProfile>> ListAsync(CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<ConnectionProfile>>([]);

    public ValueTask SaveAsync(ConnectionProfile profile, string? password, string? sshSecret, CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask DeleteAsync(Guid id, CancellationToken ct) => ValueTask.CompletedTask;

    public ValueTask<string?> GetPasswordAsync(Guid id, CancellationToken ct) => ValueTask.FromResult(password);

    public ValueTask<string?> GetSshSecretAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<string?>(null);
}

/// <summary>SSH tunnel factory for scenarios that never tunnel.</summary>
internal sealed class ScenarioTunnelFactory : ISshTunnelFactory
{
    public ValueTask<ISshTunnel> OpenAsync(SshTunnelSettings settings, string? secret, string remoteHost, int remotePort, SshHostKeyPrompt? prompt, CancellationToken ct) =>
        throw new NotSupportedException();
}

/// <summary>Dialog service that confirms everything, picks <see cref="SavePath"/> for save dialogs and records (or, with <c>throwOnError</c>, throws) the errors it is asked to show.</summary>
internal sealed class ScenarioDialogs(bool throwOnError = false) : Squill.Presentation.IDialogService
{
    /// <summary>Gets the errors shown so far.</summary>
    public List<(string Title, string Message)> Errors { get; } = [];

    /// <summary>Gets or sets the path the save dialog returns.</summary>
    public string? SavePath { get; set; }

    public ValueTask<bool> ConfirmSshHostKeyAsync(SshHostKeyRequest request) => ValueTask.FromResult(false);

    public ValueTask<Squill.Presentation.Safety.ProductionConfirmationResult> ConfirmProductionAsync(Squill.Presentation.Safety.ProductionConfirmationRequest request) =>
        ValueTask.FromResult(new Squill.Presentation.Safety.ProductionConfirmationResult(true, false));

    public ValueTask<Squill.Presentation.Safety.TransactionChoice> AskTransactionAsync(Squill.Presentation.Safety.TransactionCloseRequest request) =>
        ValueTask.FromResult(Squill.Presentation.Safety.TransactionChoice.Rollback);

    public ValueTask<bool> ConfirmAsync(string title, string message) => ValueTask.FromResult(true);

    public ValueTask<string?> PromptAsync(string title, string message, string? initial) => ValueTask.FromResult(initial);

    public ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension) => ValueTask.FromResult(SavePath);

    public ValueTask ShowErrorAsync(string title, string message)
    {
        if (throwOnError)
            return ValueTask.FromException(new InvalidOperationException($"{title}: {message}"));
        Errors.Add((title, message));
        return ValueTask.CompletedTask;
    }
}

/// <summary>Opens the source and target sessions the two-database scenarios start from.</summary>
internal static class ScenarioSessions
{
    /// <summary>Optionally creates the target database, then opens both profiles through a <see cref="SessionManager"/>.</summary>
    /// <param name="provider">The provider of the engine under test.</param>
    /// <param name="source">Profile of the source database.</param>
    /// <param name="target">Profile of the target database.</param>
    /// <param name="password">The password of both profiles, or <c>null</c>.</param>
    /// <param name="createTargetSql">A statement run through <paramref name="source"/> that creates the target database, or <c>null</c> when it already exists.</param>
    /// <returns>The manager (the caller closes both sessions through it) and the two sessions.</returns>
    public static async Task<(SessionManager Manager, ConnectionSession Source, ConnectionSession Target)> OpenPairAsync(IDatabaseProvider provider, ConnectionProfile source, ConnectionProfile target, string? password, string? createTargetSql)
    {
        if (createTargetSql is not null)
        {
            await using var admin = await provider.OpenAsync(source, password, CancellationToken.None);
            await using var reader = await admin.ExecuteAsync(createTargetSql, [], CancellationToken.None);
            await reader.ReadAllAsync(100, CancellationToken.None);
        }

        var registry = new ProviderRegistry();
        registry.Register(provider);
        var manager = new SessionManager(registry, new ScenarioProfileStore(password), new ScenarioTunnelFactory());
        return (manager, await manager.OpenAsync(source, CancellationToken.None), await manager.OpenAsync(target, CancellationToken.None));
    }
}
