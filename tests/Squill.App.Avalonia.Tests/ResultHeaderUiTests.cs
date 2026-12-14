using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.App.Avalonia.Tests;

// The two-row result header (P21-117): no label wraps at any width, in both languages, and it folds in the order ResultHeaderLayout defines.
[Collection("Headless")]
public sealed class ResultHeaderUiTests
{
    private static readonly string[] Setup = ["CREATE TABLE t (id INTEGER PRIMARY KEY, name TEXT NOT NULL)", "INSERT INTO t (name) VALUES ('a'), ('b')", "CREATE TABLE nopk (x INTEGER)"];
    private static readonly double[] Widths = [1600, 1300, 1100, 1000, 900, 800, 700, 600, 500, 400];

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

    private static async Task RunAsync(UiLanguage language, Func<QueryTabView, QueryTabViewModel, Task> body, double windowWidth = 900)
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-header-{Guid.NewGuid():N}.db");
        await Headless.Dispatch(async () =>
        {
            using var _ = UiText.Override(language);
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            foreach (var sql in Setup)
                await (await connection.ExecuteAsync(sql, [], CancellationToken.None)).DisposeAsync();
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), new AvaloniaSqlEditor(), new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            var view = new QueryTabView { DataContext = tab };
            var window = new Window { Width = windowWidth, Height = 600, Content = view };
            window.Show();
            try
            {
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

    private static async Task RunSqlAsync(QueryTabViewModel tab, string sql)
    {
        tab.Editor.Text = sql;
        await tab.RunCommand.ExecuteAsync(null);
    }

    // A headless window ignores a new Width once shown: lay the view out at the size under test (see LayoutOverlapTests.Check).
    private static void LayOut(QueryTabView view, double width)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            foreach (var layoutable in view.GetVisualDescendants().OfType<Layoutable>())
                layoutable.InvalidateMeasure();
            view.InvalidateMeasure();
            view.Measure(new Size(width, 700));
            view.Arrange(new Rect(0, 0, width, 700));
        }
    }

    private static List<TextBlock> HeaderTexts(QueryTabView view) =>
        view.FindControl<Border>("ViewRow")!.GetVisualDescendants().Concat(view.FindControl<Border>("EditRow")!.GetVisualDescendants())
            .OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();

    // Folding is cumulative, so the level is the highest fold that is on.
    private static ResultHeaderLevel LevelOf(QueryTabView view, bool editable)
    {
        if (view.FindControl<Button>("ViewMore")!.IsVisible)
            return ResultHeaderLevel.Overflow;
        if (!view.FindControl<TextBlock>("GridLabel")!.IsVisible)
            return ResultHeaderLevel.CompactViewToggle;
        if (editable && !view.FindControl<TextBlock>("AddLabel")!.IsVisible)
            return ResultHeaderLevel.CompactEditButtons;
        if (!view.FindControl<TextBlock>("ExportLabel")!.IsVisible)
            return ResultHeaderLevel.CompactViewTools;
        if (editable && !view.FindControl<TextBlock>("KeyText")!.IsVisible)
            return ResultHeaderLevel.NoSecondaryText;
        return ResultHeaderLevel.Full;
    }

    private static async Task<List<ResultHeaderLevel>> WalkAsync(QueryTabView view, QueryTabViewModel tab, string sql, bool editable)
    {
        await RunSqlAsync(tab, sql);
        var levels = new List<ResultHeaderLevel>();
        LayOut(view, Widths[0]);
        var heights = HeaderTexts(view).ToDictionary(t => t, t => t.Bounds.Height);
        Assert.NotEmpty(heights);
        foreach (var width in Widths)
        {
            LayOut(view, width);
            var problems = new List<string>();
            foreach (var text in HeaderTexts(view))
            {
                if (heights.TryGetValue(text, out var one) && Math.Abs(text.Bounds.Height - one) > 0.5)
                    problems.Add($"'{text.Text}' is {text.Bounds.Height} high, one line is {one}");
            }

            // 400 px is below the point where the rows clip on the right (as the card allows): only the one-line rule applies there.
            if (width >= 600)
            {
                problems.AddRange(TextOverlap.Find(view.FindControl<Border>("ViewRow")!));
                problems.AddRange(TextOverlap.Find(view.FindControl<Border>("EditRow")!));
            }

            Assert.True(problems.Count == 0, $"{UiText.Culture.Name} @{width}: " + string.Join("; ", problems));
            var row = view.FindControl<Border>("ViewRow")!;
            Assert.True(Math.Abs(row.Bounds.Width - width) < 1, $"the row is as wide as the view ({row.Bounds.Width} of {width})");
            var level = LevelOf(view, editable);
            levels.Add(level);
            if (level != ResultHeaderLevel.Overflow)
                Assert.True(((Control)row.Child!).DesiredSize.Width <= width - 2 * ResultHeaderLayout.HorizontalPadding + 1, $"the view row fits at level {level} ({width})");
        }

        for (var i = 1; i < levels.Count; i++)
            Assert.True(levels[i] >= levels[i - 1], $"a narrower view never unfolds: {string.Join(",", levels)}");
        return levels;
    }

    [Fact]
    public async Task EditableResult_NeverWrapsAndFoldsInOrder_InBothLanguages()
    {
        List<ResultHeaderLevel> english = [], french = [];
        await RunAsync(UiLanguage.English, async (view, tab) => english = await WalkAsync(view, tab, "SELECT * FROM t", true));
        await RunAsync(UiLanguage.French, async (view, tab) => french = await WalkAsync(view, tab, "SELECT * FROM t", true));
        for (var i = 0; i < Widths.Length; i++)
            Assert.True(french[i] >= english[i], $"French folds at least as early as English at {Widths[i]}: {english[i]} vs {french[i]}");
        Assert.True(Enumerable.Range(0, Widths.Length).Any(i => french[i] > english[i]), $"en {string.Join(",", english)} fr {string.Join(",", french)}");
        Assert.Equal(ResultHeaderLevel.Overflow, french[^1]);
    }

    [Fact]
    public async Task ReadOnlyResult_NeverWraps_InBothLanguages()
    {
        await RunAsync(UiLanguage.English, (view, tab) => WalkAsync(view, tab, "SELECT * FROM nopk", false));
        await RunAsync(UiLanguage.French, (view, tab) => WalkAsync(view, tab, "SELECT * FROM nopk", false));
    }

    [Fact]
    public Task DeleteAndRevert_FollowTheSelection_AndTheOverflowMenusHoldTheMovedItems() => RunAsync(UiLanguage.English, async (view, tab) =>
    {
        await RunSqlAsync(tab, "SELECT * FROM t");
        var delete = view.FindControl<Button>("DeleteRows")!;
        var revert = view.FindControl<Button>("RevertRows")!;
        Assert.False(delete.IsEnabled);
        Assert.False(revert.IsEnabled);

        var result = tab.SelectedResult!;
        result.Editor!.TrySetCell(0, 1, "z");
        result.Selection!.SelectCell(0, 0, false);
        Assert.True(delete.IsEnabled);
        Assert.True(revert.IsEnabled);
        result.Selection.SelectCell(1, 0, false);
        Assert.True(delete.IsEnabled);
        Assert.False(revert.IsEnabled);

        LayOut(view, 400);
        Assert.Equal(ResultHeaderLevel.Overflow, LevelOf(view, true));
        Assert.False(view.FindControl<Button>("ExportButton")!.IsVisible);
        Assert.False(delete.IsVisible);
        Assert.Equal(["Export CSV", "Export JSON"], ((MenuFlyout)view.FindControl<Button>("ViewMore")!.Flyout!).Items.OfType<MenuItem>().Select(i => (string?)i.Header).ToArray());
        var edit = ((MenuFlyout)view.FindControl<Button>("EditMore")!.Flyout!).Items.OfType<MenuItem>().ToList();
        Assert.Equal(["Delete", "Revert"], edit.Select(i => (string?)i.Header).ToArray());
        Assert.True(edit[0].IsEnabled);
        Assert.False(edit[1].IsEnabled);
    });

    [Fact]
    public Task CompactSearch_OpensAFlyoutHostingTheSameBox() => RunAsync(UiLanguage.English, async (view, tab) =>
    {
        await RunSqlAsync(tab, "SELECT * FROM t");
        var search = view.FindControl<ResultSearchBox>("ResultSearch")!;
        var icon = search.FindControl<Button>("IconButton")!;
        var box = search.FindControl<TextBox>("Search")!;
        Assert.True(icon.IsVisible);
        Assert.False(search.FindControl<Panel>("Host")!.IsVisible);

        var flyout = (Flyout)icon.Flyout!;
        search.FocusSearch();
        Assert.True(flyout.IsOpen);
        Assert.Same(box, flyout.Content);
        flyout.Hide();
        Assert.Null(flyout.Content);

        search.SetCompact(false);
        Assert.False(icon.IsVisible);
        Assert.Same(search.FindControl<Panel>("Host"), box.Parent);
        TopLevel.GetTopLevel(view)!.UpdateLayout();
        // The adornments are part of the box again after the round trip through the flyout (they once vanished).
        Assert.Same(box, search.FindControl<Border>("Shortcut")!.FindAncestorOfType<TextBox>());
        Assert.True(search.FindControl<Border>("Shortcut")!.Bounds.Width > 0);
    }, 400);
}
