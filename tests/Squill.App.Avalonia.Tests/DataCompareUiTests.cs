using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform;
using Squill.Platform.Secrets;
using Squill.Presentation;
using Squill.Presentation.Compare;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class DataCompareUiTests
{
    private static ConnectionProfile Sqlite(string dir, string name) =>
        new(Guid.NewGuid(), name, DatabaseDialect.Sqlite, null, null, null, null, Path.Combine(dir, name + ".db"), null);

    private static async Task RunAsync(Squill.Presentation.Workspace.WorkspaceViewModel workspace, string sql)
    {
        workspace.ActiveTab!.Editor.Text = sql;
        await workspace.ActiveTab.RunAllCommand.ExecuteAsync(null);
    }

    // Source and target both hold t(id, name): 1 identical, 2 changed, 3 only in source, 4 only in target.
    private static async Task WithCompareAsync(Func<MainWindow, DataCompareView, DataCompareViewModel, Task> body)
    {
        var dir = Path.Combine(Path.GetTempPath(), "squill-dcmp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await Headless.Dispatch(async () =>
            {
                var providers = new ProviderRegistry();
                providers.Register(new SqliteDatabaseProvider());
                var services = AppComposition.Create(new TestPlatform(providers), new AppPaths(dir), secretStore: new InMemorySecretStore());
                var window = new MainWindow { DataContext = services.Workspace, Width = 1280, Height = 800 };
                window.Attach(services, dir);
                window.Show();
                var workspace = services.Workspace;
                await workspace.ConnectCommand.ExecuteAsync(Sqlite(dir, "dev"));
                await RunAsync(workspace, "create table t (id integer primary key, name text); insert into t values (1,'a'),(2,'b'),(3,'c');");
                await workspace.ConnectCommand.ExecuteAsync(Sqlite(dir, "prod"));
                await RunAsync(workspace, "create table t (id integer primary key, name text); insert into t values (1,'a'),(2,'x'),(4,'d');");
                try
                {
                    workspace.OpenDataCompareCommand.Execute(null);
                    var compare = Assert.Single(workspace.DataCompares);
                    var view = window.GetLogicalDescendants().OfType<DataCompareView>().Single();
                    compare.Source = compare.Sources.First(e => e.Session.Profile.Name == "dev");
                    compare.Target = compare.Targets.First(e => e.Session.Profile.Name == "prod");
                    compare.SourceTable = compare.SourceTables.First(t => t.Name == "t");
                    compare.TargetTable = compare.TargetTables.First(t => t.Name == "t");
                    await compare.CompareCommand.ExecuteAsync(null);
                    await body(window, view, compare);
                }
                finally
                {
                    window.Close();
                }
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
            }
        }
    }

    private static async Task SettleAsync() => await Task.Delay(400, TestContext.Current.CancellationToken);

    [Fact]
    public async Task TheTab_IsShownByTheWindow_AndListsEveryDifference()
    {
        await WithCompareAsync(async (_, view, compare) =>
        {
            await SettleAsync();

            Assert.True(view.IsVisible);
            Assert.Equal(3, compare.Items.Count);
            var texts = view.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
            Assert.Contains(UiText.Format("datacompare.identical", 1), texts);
            Assert.Contains(view.GetLogicalDescendants().OfType<ToggleButton>(), b => (b.Content as string)?.StartsWith("+ ", StringComparison.Ordinal) == true);
        });
    }

    [Fact]
    public async Task ASummaryChip_HidesItsKindFromTheList()
    {
        await WithCompareAsync(async (_, view, _) =>
        {
            await SettleAsync();
            var before = view.GetLogicalDescendants().OfType<Border>().Count(b => b.Padding == new global::Avalonia.Thickness(16, 6));
            var chip = view.GetLogicalDescendants().OfType<ToggleButton>().First(b => (b.Content as string)?.StartsWith("+ ", StringComparison.Ordinal) == true);

            chip.IsChecked = false;
            await SettleAsync();
            var after = view.GetLogicalDescendants().OfType<Border>().Count(b => b.Padding == new global::Avalonia.Thickness(16, 6));

            Assert.Equal(3, before);
            Assert.Equal(2, after);
        });
    }

    [Fact]
    public async Task Swap_AndGenerate_GoThroughTheViewModelCommands()
    {
        await WithCompareAsync(async (_, view, compare) =>
        {
            var generate = view.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == UiText.Get("datacompare.generate"));
            var swap = view.GetLogicalDescendants().OfType<Button>().First(b => b.Content as string == "⇄");
            var source = compare.Source;

            swap.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            await SettleAsync();
            Assert.NotEqual(source, compare.Source);

            await compare.CompareCommand.ExecuteAsync(null);
            Assert.True(generate.IsEnabled || compare.GenerateScriptCommand.CanExecute(null));
        });
    }
}
