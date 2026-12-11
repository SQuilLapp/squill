using Microsoft.UI.Xaml;
using Squill.App.WinUI.Bench;
using Squill.App.WinUI.Services;
using Squill.Data;
using Squill.Data.MySql;
using Squill.Data.ClickHouse;
using Squill.Data.Informix;
using Squill.Data.Oracle;
using Squill.Data.Postgres;
using Squill.Data.Sqlite;
using Squill.Data.SqlServer;
using Squill.App.WinUI.Controls;
using Squill.Platform;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.App.WinUI.Editors;

namespace Squill.App.WinUI;

/// <summary>Application root: builds the shared object graph and opens the main window.</summary>
public sealed partial class App : Application
{
    private static void CopyToClipboard(string text)
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(text);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }

    private Window? _window;

    /// <summary>Initializes the application.</summary>
    public App()
    {
        InitializeComponent();
        var dataDir = Environment.GetEnvironmentVariable("SQUILL_DATA_DIR");
        CrashLog.Install(new AppPaths(string.IsNullOrEmpty(dataDir) ? null : dataDir).Combine("logs", "crash.log"));
        UnhandledException += (_, e) => CrashLog.Write("Application.UnhandledException", e.Exception, e.Message);
    }

    /// <summary>Gets the root view-models shared with the other heads.</summary>
    public AppServices? Services { get; private set; }

    /// <inheritdoc />
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (GridBench.IsRequested())
        {
            _window = GridBench.Start();
            _window.Activate();
            return;
        }

        if (Views.StyleGalleryWindow.IsRequested())
        {
            _window = new Views.StyleGalleryWindow();
            _window.Activate();
            return;
        }

#if SQUILL_LOOMEDITOR
        if (EditorDemo.IsRequested())
        {
            _window = EditorDemo.Start();
            _window.Activate();
            return;
        }
#endif

        var providers = new ProviderRegistry();
        providers.Register(new SqliteDatabaseProvider());
        providers.Register(new PostgresDatabaseProvider());
        providers.Register(new MySqlDatabaseProvider());
        providers.Register(new SqlServerDatabaseProvider());
        providers.Register(new OracleDatabaseProvider());
        providers.Register(new InformixDatabaseProvider());
        providers.Register(new ClickHouseDatabaseProvider());
        var platform = new WinUiPlatformServices(providers, EditorFactory.Create);
        // SQUILL_DATA_DIR redirects profiles, settings and history (used to run against a throwaway data directory).
        var dataDir = Environment.GetEnvironmentVariable("SQUILL_DATA_DIR");
        var paths = new AppPaths(string.IsNullOrEmpty(dataDir) ? null : dataDir);
        Services = AppComposition.Create(platform, paths, new JsonDiagramLayoutStore(paths), ErDiagramCanvas.MeasureText, copyToClipboard: CopyToClipboard);
        var main = new MainWindow();
        _window = main;
        platform.AttachWindow(main);
        main.Attach(Services, paths.DataDirectory, platform.Dialogs);
        _window.Activate();
        Program.ShowMainWindow = () => main.DispatcherQueue.TryEnqueue(() =>
        {
            if (main.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Minimized } presenter)
                presenter.Restore();
            main.Activate();
        });
        _ = main.StartUpdatesAsync();
    }
}
