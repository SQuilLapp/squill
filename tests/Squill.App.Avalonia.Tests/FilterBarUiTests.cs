using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Squill.App.Avalonia.Controls;
using Avalonia.Headless;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class FilterBarUiTests
{
    private sealed class History : IQueryHistoryStore
    {
        public ValueTask AppendAsync(HistoryEntry e, CancellationToken ct) => ValueTask.CompletedTask;

        public ValueTask<IReadOnlyList<HistoryEntry>> ListAsync(int max, CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<HistoryEntry>>([]);

        public ValueTask ClearAsync(CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Settings : ISettingsStore
    {
        public ValueTask<AppSettings> LoadAsync(CancellationToken ct) => ValueTask.FromResult(AppSettings.Default);

        public ValueTask SaveAsync(AppSettings settings, CancellationToken ct) => ValueTask.CompletedTask;
    }

    private static readonly string[] Setup = ["CREATE TABLE t (id INTEGER PRIMARY KEY, name TEXT NOT NULL)", "INSERT INTO t (name) VALUES ('a'), ('b')"];

    private static async Task RunAsync(Func<QueryTabView, QueryTabViewModel, Task> body)
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-filter-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            foreach (var sql in Setup)
                await (await connection.ExecuteAsync(sql, [], CancellationToken.None)).DisposeAsync();
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), new AvaloniaSqlEditor(), new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            var view = new QueryTabView { DataContext = tab };
            var window = new Window { Width = 900, Height = 500, Content = view };
            window.Show();
            try
            {
                tab.Editor.Text = "SELECT * FROM t";
                await tab.RunCommand.ExecuteAsync(null);
                await body(view, tab);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
        try
        {
            File.Delete(file);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public Task Filter_ShowsOneChip_AndTheCrossRemovesIt() => RunAsync((view, tab) =>
    {
        var bar = view.FindControl<FilterBar>("FilterBar")!;
        Assert.True(bar.IsVisible);
        var chips = bar.FindControl<StackPanel>("Chips")!;
        Assert.Empty(chips.Children);

        var state = tab.SelectedResult!.View!;
        state.AddFilter(new GridFilter(1, GridFilterOperator.Equals, "a", null));

        var chip = Assert.Single(chips.Children);
        Assert.Contains("a", state.Filters[0].Text);
        Assert.Contains(state.Filters[0].Text, ((TextBlock)((StackPanel)((Border)chip).Child!).Children[1]).Text);
        ((Button)((StackPanel)((Border)chip).Child!).Children[2]).RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        Assert.Empty(state.Filters);
        Assert.Empty(chips.Children);
        return Task.CompletedTask;
    });

    [Fact]
    public Task SearchBox_SetsSearchTextAfterTheDelay() => RunAsync(async (view, tab) =>
    {
        var bar = view.FindControl<FilterBar>("FilterBar")!;
        var state = tab.SelectedResult!.View!;
        view.FindControl<ResultSearchBox>("ResultSearch")!.FindControl<TextBox>("Search")!.Text = "b";
        Assert.False(view.FindControl<ResultSearchBox>("ResultSearch")!.FindControl<Border>("Shortcut")!.IsVisible);

        await Task.Delay(400);
        global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.Equal("b", state.SearchText);
    });

    [Fact]
    public Task PendingChanges_DisableTheBar() => RunAsync((view, tab) =>
    {
        var bar = view.FindControl<FilterBar>("FilterBar")!;
        Assert.True(bar.FindControl<Button>("AddFilter")!.IsEnabled);

        tab.SelectedResult!.Editor!.TrySetCell(0, 1, "z");

        Assert.False(bar.FindControl<Button>("AddFilter")!.IsEnabled);
        Assert.False(view.FindControl<ResultSearchBox>("ResultSearch")!.FindControl<TextBox>("Search")!.IsEnabled);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Sort_SetsTheArrowStateOnTheCanvas() => RunAsync((view, tab) =>
    {
        var canvas = view.FindControl<DataGridView>("ResultGrid")!.Canvas;
        Assert.Equal(-1, canvas.SortColumn);

        tab.SelectedResult!.View!.SetSort(new GridSort(1, true));

        Assert.Equal(1, canvas.SortColumn);
        Assert.True(canvas.SortDescending);
        return Task.CompletedTask;
    });

    [Fact]
    public Task MenuRequest_OpensTheMenuOfThatColumn_AndApplyAddsOneInFilter() => RunAsync(async (view, tab) =>
    {
        var canvas = view.FindControl<DataGridView>("ResultGrid")!.Canvas;
        var state = tab.SelectedResult!.View!;
        canvas.Selection.SelectCell(0, 1, false);
        canvas.Focus();

        canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Apps });

        Assert.Equal(1, canvas.MenuColumn);
        var menu = Assert.IsType<Grid>(view.ColumnMenuContent);
        var values = menu.GetVisualDescendants().OfType<ListBox>().Single();
        for (var i = 0; i < 20 && values.ItemsSource is not IReadOnlyList<ValueItem> { Count: > 0 }; i++)
        {
            await Task.Delay(50);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        var items = Assert.IsAssignableFrom<IReadOnlyList<ValueItem>>(values.ItemsSource);
        items[0].IsChecked = false;
        menu.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Apply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        var chip = Assert.Single(state.Filters);
        Assert.Equal(GridFilterOperator.In, chip.Filter.Operator);
        Assert.Contains(1, canvas.FilteredColumns);
    });

    [Fact]
    public Task ColumnMenu_ViewAsMap_ShowsTheOverlayAndCloseHidesIt() => RunAsync(async (view, tab) =>
    {
        var canvas = view.FindControl<DataGridView>("ResultGrid")!.Canvas;
        canvas.Selection.SelectCell(0, 1, false);
        canvas.Focus();
        canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Apps });
        var menu = Assert.IsType<Grid>(view.ColumnMenuContent);
        var host = view.FindControl<Border>("MapHost")!;
        Assert.False(host.IsVisible);

        menu.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ViewAsMap").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        for (var i = 0; i < 50 && !host.IsVisible; i++)
        {
            await Task.Delay(50);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.True(host.IsVisible);
        Assert.Equal("name", view.FindControl<TextBlock>("MapTitle")!.Text);
        Assert.Equal(GeometryStatus.Invalid, view.FindControl<GeometryViewer>("MapViewer")!.Canvas.Model!.Status);

        view.FindControl<Button>("MapClose")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(host.IsVisible);
    });

    [Fact]
    public Task ColumnMenu_Statistics_ExpandShowsRows_AndComputeOnServerFillsTheTable() => RunAsync(async (view, tab) =>
    {
        var canvas = view.FindControl<DataGridView>("ResultGrid")!.Canvas;
        canvas.Selection.SelectCell(0, 1, false);
        canvas.Focus();
        canvas.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Apps });
        var menu = Assert.IsType<Grid>(view.ColumnMenuContent);
        var expander = menu.GetVisualDescendants().OfType<Expander>().Single(x => x.Name == "Statistics");

        expander.IsExpanded = true;
        var content = ((ScrollViewer)expander.Content!).Content!;
        for (var i = 0; i < 50 && ((StackPanel)content).Children.OfType<StackPanel>().First().Children.Count == 0; i++)
        {
            await Task.Delay(50);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        var rows = ((StackPanel)content).Children.OfType<StackPanel>().First();
        Assert.True(rows.Children.Count >= 3);

        var server = ((StackPanel)content).Children.OfType<Button>().Single(b => b.Name == "ComputeOnServer");
        Assert.True(server.IsVisible);
        server.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var serverRows = ((StackPanel)content).Children.OfType<StackPanel>().Last();
        for (var i = 0; i < 50 && serverRows.Children.Count == 0; i++)
        {
            await Task.Delay(50);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.True(serverRows.Children.Count >= 5);
    });


    [Fact]
    public Task ChartToggle_ReplacesTheGridAndBuildsTheChartData() => RunAsync(async (view, tab) =>
    {
        var grid = view.FindControl<DataGridView>("ResultGrid")!;
        var chart = view.FindControl<ChartView>("Chart")!;
        Assert.True(view.FindControl<StackPanel>("ViewToggle")!.IsVisible);
        Assert.True(grid.IsVisible);
        Assert.False(chart.IsVisible);

        view.FindControl<ToggleButton>("ChartToggle")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(chart.IsVisible);
        Assert.False(grid.IsVisible);
        Assert.Equal(2, chart.YBoxes.Count());
        for (var i = 0; i < 50 && chart.Canvas.Data is null; i++)
        {
            await Task.Delay(50);
            global::Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.NotNull(chart.Canvas.Data);

        view.FindControl<ToggleButton>("GridToggle")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(grid.IsVisible);
        Assert.False(chart.IsVisible);
    });
}
