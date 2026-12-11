using Avalonia.Input.Platform;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Squill.App.Avalonia.Bench;
using Squill.App.Avalonia.Services;
using Squill.Data;
using Squill.Data.MySql;
using Squill.Data.ClickHouse;
using Squill.Data.Informix;
using Squill.Data.Oracle;
using Squill.Data.Postgres;
using Squill.Data.Sqlite;
using Squill.Data.SqlServer;
using Squill.Presentation;
using Squill.Platform;
using Squill.Platform.Settings;
using Squill.Presentation.Editor;
using Squill.Platform.Storage;
using Squill.Presentation.Settings;
using Squill.App.Avalonia.Controls;
using Squill.App.Avalonia.Views;

namespace Squill.App.Avalonia;

/// <summary>Application root: loads the resources and builds the shared object graph.</summary>
public sealed partial class App : Application
{
    private AppPaths? _paths;

    /// <summary>Gets the root view-models shared with the other heads.</summary>
    public AppServices? Services { get; private set; }

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var providers = new ProviderRegistry();
            providers.Register(new SqliteDatabaseProvider());
            providers.Register(new PostgresDatabaseProvider());
            providers.Register(new MySqlDatabaseProvider());
            providers.Register(new SqlServerDatabaseProvider());
            providers.Register(new OracleDatabaseProvider());
            providers.Register(new InformixDatabaseProvider());
            providers.Register(new ClickHouseDatabaseProvider());
            var platform = new AvaloniaPlatformServices(providers, () => new Editors.AvaloniaSqlEditor());
            // SQUILL_DATA_DIR redirects profiles, settings and history (used to run against a throwaway data directory).
            var dataDir = Environment.GetEnvironmentVariable("SQUILL_DATA_DIR");
            _paths = new AppPaths(string.IsNullOrEmpty(dataDir) ? null : dataDir);
            Services = AppComposition.Create(platform, _paths, new JsonDiagramLayoutStore(_paths), ErDiagramCanvas.MeasureText,
                copyToClipboard: text => _ = desktop.MainWindow?.Clipboard?.SetTextAsync(text));
            desktop.MainWindow = GridBench.IsRequested(desktop.Args) ? GridBench.Start(desktop)
                : Environment.GetEnvironmentVariable("SQUILL_STYLE_GALLERY") == "1" ? new StyleGallery()
                : CreateMainWindow(Services);
            if (desktop.MainWindow is MainWindow main)
            {
                desktop.ShutdownRequested += main.OnShutdownRequested;
                Program.ShowMainWindow = () => global::Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (main.WindowState == global::Avalonia.Controls.WindowState.Minimized)
                        main.WindowState = global::Avalonia.Controls.WindowState.Normal;
                    main.Activate();
                });
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private MainWindow CreateMainWindow(AppServices services)
    {
        services.Settings.ThemeChanged += (_, _) => ApplyTheme(services.Settings);
        services.Settings.LoadCommand.Execute(null);
        var loading = services.Workspace.ConnectionList.LoadCommand.ExecuteAsync(null);
        var window = new MainWindow { DataContext = services.Workspace };
        window.Attach(services, _paths!.DataDirectory, loading);
        window.Opened += async (_, _) => await window.StartUpdatesAsync();
        return window;
    }

    private void ApplyTheme(SettingsViewModel settings)
    {
        var wanted = settings.Theme switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
        RequestedThemeVariant = wanted;
        var custom = settings.ThemeOptions.FirstOrDefault(o => o.Name == settings.CustomTheme)?.Result.Theme;
        if (!ThemeOverrides.Apply(this, custom))
            return;
        // Canvases cache colours and repaint on ActualThemeVariantChanged: flip to the other variant and back after the brushes changed.
        RequestedThemeVariant = ActualThemeVariant == ThemeVariant.Light ? ThemeVariant.Dark : ThemeVariant.Light;
        RequestedThemeVariant = wanted;
    }
}
