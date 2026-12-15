using System.Globalization;
using Squill.Data;
using Squill.Core;
using Squill.Platform;
using Squill.Platform.Lifecycle;
using Squill.Platform.Profiles;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Platform.Ssh;
using Squill.Platform.Storage;
using Squill.Platform.Updates;
using Squill.Presentation.Connections;
using Squill.Presentation.Editor;
using Squill.Presentation.Localization;
using Squill.Presentation.Panels;
using Squill.Presentation.Sessions;
using Squill.Presentation.Settings;
using Squill.Presentation.Terminal;
using Squill.Presentation.Updates;
using Squill.Presentation.Workspace;

namespace Squill.Presentation;

/// <summary>What each head provides so the shared object graph can be built.</summary>
public interface IPlatformServices
{
    /// <summary>Gets the dispatcher of the UI thread.</summary>
    IUiDispatcher Dispatcher { get; }

    /// <summary>Gets the modal dialogs of the head.</summary>
    IDialogService Dialogs { get; }

    /// <summary>Gets the factory creating the head's SQL editor for a new tab.</summary>
    Func<ISqlEditor> EditorFactory { get; }

    /// <summary>Gets the registry the head filled with the database providers it ships.</summary>
    ProviderRegistry Providers { get; }

    /// <summary>Gets the factory creating the head's terminal host, or <see langword="null"/> when the head has no terminal tabs.</summary>
    Func<ITerminalHost>? TerminalHostFactory => null;
}

/// <summary>The root view-models built by <see cref="AppComposition"/>.</summary>
/// <param name="Workspace">The shell view-model.</param>
/// <param name="History">The query history panel.</param>
/// <param name="Snippets">The snippets panel.</param>
/// <param name="Files">The Files panel (script folders, favorites).</param>
/// <param name="Settings">The settings, including the theme.</param>
/// <param name="RunKind">How this start relates to the previous one (first run, updated, downgraded or same).</param>
/// <param name="Updates">The update flow shared by the banner, the dialog and the About view.</param>
/// <param name="About">The About dialog's view-model.</param>
/// <param name="Keymap">The keyboard shortcuts of every action, with the user's overrides.</param>
/// <param name="Assistant">The "AI assistant" settings page.</param>
public sealed record AppServices(
    WorkspaceViewModel Workspace,
    HistoryViewModel History,
    SnippetsViewModel Snippets,
    FilesPanelViewModel Files,
    SettingsViewModel Settings,
    RunKind RunKind,
    UpdateViewModel Updates,
    AboutViewModel About,
    Squill.Presentation.Keymap.KeymapService Keymap,
    Squill.Presentation.Assistant.AssistantSettingsViewModel Assistant);

/// <summary>Builds the object graph shared by all heads.</summary>
public static class AppComposition
{
    // One client for the process; the timeout bounds each assistant call. Nothing is sent until the user confirms a preview.
    private static readonly HttpClient AssistantHttp = new() { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>Creates the stores and view-models.</summary>
    /// <param name="platform">The services supplied by the head.</param>
    /// <param name="paths">Application paths; <see langword="null"/> uses the per-user default (tests pass a temporary directory).</param>
    /// <param name="diagramStore">Persists ER diagram layouts; <see langword="null"/> disables the diagram.</param>
    /// <param name="measureText">Text measurer of the head's diagram font; <see langword="null"/> disables the diagram.</param>
    /// <param name="currentVersion">Version of the running build; <see langword="null"/> uses <see cref="AppVersion.Current"/> (tests pass their own).</param>
    /// <param name="updateEngine">Update engine; <see langword="null"/> uses the Velopack engine over the GitHub releases (tests pass a fake).</param>
    /// <param name="secretStore">Holds the profile passwords; <see langword="null"/> uses the store native to the operating system (tests pass an in-memory one, as a CI runner has no libsecret).</param>
    /// <param name="copyToClipboard">Puts text on the clipboard for the assistant's Copy button; <see langword="null"/> when the head has none.</param>
    /// <returns>The root view-models.</returns>
    public static AppServices Create(
        IPlatformServices platform,
        AppPaths? paths = null,
        IDiagramLayoutStore? diagramStore = null,
        Func<string, double>? measureText = null,
        string? currentVersion = null,
        IUpdateEngine? updateEngine = null,
        ISecretStore? secretStore = null,
        Action<string>? copyToClipboard = null)
    {
        ArgumentNullException.ThrowIfNull(platform);
        paths ??= new AppPaths();
        currentVersion ??= AppVersion.Current;
        var installState = new InstallStateStore(paths);
        var previousVersion = installState.Load()?.LastRunVersion;
        var runKind = installState.Record(currentVersion);
        var ibmLicence = new Squill.Presentation.Licensing.IbmLicenceGate(installState, currentVersion, platform.Dialogs);
        platform.Providers.Wrap(DatabaseDialect.Informix, inner => new Squill.Presentation.Licensing.IbmLicenceGatedProvider(inner, ibmLicence));
        secretStore ??= SecretStoreFactory.Create(paths.DataDirectory);
        var profiles = new JsonProfileStore(paths, secretStore);
        var history = new JsonQueryHistoryStore(paths);
        var settings = new JsonSettingsStore(paths);
        LanguageSetup.Apply(settings, Environment.GetEnvironmentVariable("SQUILL_LANGUAGE"), CultureInfo.CurrentUICulture);
        var sessions = new SessionManager(
            platform.Providers, profiles, new SshNetTunnelFactory(new JsonKnownHostsStore(paths)),
            (request, _) => platform.Dialogs.ConfirmSshHostKeyAsync(request),
            dialogs: platform.Dialogs);
        var list = new ConnectionListViewModel(profiles, platform.Providers, platform.Dialogs);
        var workspace = new WorkspaceViewModel(
            sessions, list, history, settings, platform.Dispatcher, platform.Dialogs, platform.EditorFactory,
            profiles, platform.TerminalHostFactory, diagramStore: diagramStore, measureText: measureText, tableFilters: new JsonTableFilterStore(paths),
            recent: new JsonRecentConnectionsStore(paths));
        var updates = new UpdateViewModel(
            new UpdateService(
                updateEngine ?? UpdateEngineFactory.Create("https://github.com/squillapp/squill", Environment.GetEnvironmentVariable("SQUILL_UPDATE_FEED")),
                settings,
                new JsonUpdateStateStore(paths),
                SemanticVersion.Parse(currentVersion, CultureInfo.InvariantCulture)),
            platform.Dispatcher,
            settings);
        var assistantProviders = (Func<Squill.Platform.Assistant.AssistantSettings, Squill.Platform.Assistant.IAssistantProvider>)(a => a.Provider == Squill.Platform.Assistant.AssistantProviderKind.Anthropic
            ? new Squill.Platform.Assistant.AnthropicProvider(AssistantHttp, a, secretStore)
            : a.Provider == Squill.Platform.Assistant.AssistantProviderKind.Cli
                ? new Squill.Platform.Assistant.CliAssistantProvider(a, new Squill.Platform.Processes.BoundedProcessRunner())
                : new Squill.Platform.Assistant.OpenAiCompatibleProvider(AssistantHttp, a, secretStore));
        workspace.AssistantFactory = tab => new Squill.Presentation.Assistant.AssistantViewModel(
            tab.Editor, tab.Session.Profile, () => tab.Session.Schema, settings, secretStore, assistantProviders, () => tab.LastFailure, copyToClipboard, () => tab.SelectedResult?.DisplayGrid, workspace.AssistantPanel);
        workspace.RecentFilesStore = new Squill.Platform.Files.JsonRecentFilesStore(paths);
        workspace.BookmarkStore = new Squill.Platform.Files.JsonBookmarkStore(paths);
        workspace.LocalHistoryStore = new Squill.Platform.LocalHistory.FileLocalHistoryStore(paths);
        updates.ConfirmRestartAsync = workspace.ConfirmCloseAsync;
        var snippetStore = new JsonSnippetStore(paths);
        workspace.SnippetStore = snippetStore;
        return new AppServices(
            workspace,
            new HistoryViewModel(history, workspace, platform.Dialogs),
            new SnippetsViewModel(snippetStore, workspace, platform.Dialogs),
            new FilesPanelViewModel(settings, new Squill.Platform.Files.OsFileShell(), workspace, platform.Dialogs, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SQuilL scripts"), new Squill.Platform.Git.GitClient()),
            new SettingsViewModel(settings, themes: new Squill.Platform.Settings.ThemeStore(paths)),
            runKind,
            updates,
            new AboutViewModel(updates, paths.DataDirectory, runKind, previousVersion, currentVersion, AboutViewModel.ReadEmbeddedChangelog()),
            new Squill.Presentation.Keymap.KeymapService(new Squill.Platform.Files.JsonKeymapStore(paths), OperatingSystem.IsMacOS()),
            new Squill.Presentation.Assistant.AssistantSettingsViewModel(settings, secretStore, assistantProviders));
    }
}
