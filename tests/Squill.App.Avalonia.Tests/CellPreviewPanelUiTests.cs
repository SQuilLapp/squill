using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Services;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;
using Squill.Presentation.Results;
using Squill.Presentation.Sessions;
using LoomEditor.Core.Model;
using LoomRange = LoomEditor.Core.Text.Range;
using LoomEdit = LoomEditor.Core.Text.TextEdit;
using Xunit;
using LoomControl = global::LoomEditor.Avalonia.Controls.LoomEditor;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class CellPreviewPanelUiTests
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

    [Fact]
    public async Task PreviewPane_JsonValue_BuildsTheTreeAndTextModeHidesIt()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = "SELECT '{\"a\":[1,2,3]}' AS j;" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            result.Selection!.SelectCell(0, 0, false);

            var preview = result.Preview!;
            await preview.TreePending;
            Assert.Equal(JsonViewMode.Tree, preview.ViewMode);
            Assert.Equal(JsonTreeStatus.Ready, preview.Tree!.Status);
            Assert.True(preview.IsTreeShown);
            preview.ViewMode = JsonViewMode.Text;
            Assert.False(preview.IsTreeShown);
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
    public async Task PreviewPane_JsonValue_ShowsTheTreeAndTheToggleSwitchesToText()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = "SELECT '{\"a\":[1,2,3]}' AS j;" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            var pane = new CellPreviewPanel();
            pane.Attach(result.Preview);
            result.Selection!.SelectCell(0, 0, false);
            await result.Preview!.TreePending;

            var tree = pane.GetLogicalDescendants().OfType<JsonTreeList>().Single();
            var box = pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
            var buttons = pane.GetLogicalDescendants().OfType<Button>().ToArray();
            Assert.True(tree.IsVisible);
            Assert.True(tree.SearchBox.IsVisible);
            Assert.False(box.IsVisible);
            Assert.DoesNotContain(buttons, b => b.IsVisible && (string?)b.Content == UiText.Get("preview.format"));

            var text = pane.GetLogicalDescendants().OfType<ToggleButton>().Single(b => b.IsVisible && (b.Content as TextBlock)?.Text == UiText.Get("json.viewText"));
            text.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.False(tree.IsVisible);
            Assert.False(box.IsVisible);
            Assert.True(pane.GetLogicalDescendants().OfType<LoomControl>().Single().IsVisible);
            Assert.Contains(pane.GetLogicalDescendants().OfType<Button>(), b => b.IsVisible && (string?)b.Content == UiText.Get("preview.format"));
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
    public async Task JsonTreeList_KeysExpandAndCollapseAndEnterPagesTheShowMoreRow()
    {
        await Headless.Session.Dispatch(async () =>
        {
            var items = string.Join(",", Enumerable.Range(0, 600));
            using var model = await JsonTreeViewModel.CreateAsync("{\"a\":[" + items + "],\"b\":1}");
            var list = new JsonTreeList();
            list.Attach(model);
            var box = list.GetLogicalDescendants().OfType<ListBox>().Single();
            Assert.Equal(3, box.ItemCount);

            box.SelectedIndex = 1;
            Press(box, global::Avalonia.Input.Key.Right);
            Assert.Equal(3 + 501, box.ItemCount);
            Press(box, global::Avalonia.Input.Key.Left);
            Assert.Equal(3, box.ItemCount);
            Press(box, global::Avalonia.Input.Key.Enter);
            Assert.Equal(3 + 501, box.ItemCount);

            box.SelectedIndex = 501;
            Press(box, global::Avalonia.Input.Key.Enter);
            Assert.Equal(3 + 601, box.ItemCount);

            static void Press(ListBox target, global::Avalonia.Input.Key key) => target.RaiseEvent(new global::Avalonia.Input.KeyEventArgs { RoutedEvent = global::Avalonia.Input.InputElement.KeyDownEvent, Key = key });
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task PreviewPane_GeoJsonValue_OffersTheMapAndDrawsTheShapes()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = "SELECT '{\"type\":\"Polygon\",\"coordinates\":[[[0,0],[10,0],[10,6],[0,0]]]}' AS g, 'plain' AS t;" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            var pane = new CellPreviewPanel();
            pane.Attach(result.Preview);

            result.Selection!.SelectCell(1, 0, false);
            var toggle = pane.GetLogicalDescendants().OfType<ToggleButton>().Single(b => (b.Content as TextBlock)?.Text == UiText.Get("geometry.viewMap"));
            Assert.False(toggle.IsVisible);

            result.Selection.SelectCell(0, 0, false);
            Assert.True(toggle.IsVisible);
            var viewer = pane.GetLogicalDescendants().OfType<GeometryViewer>().Single();
            Assert.False(viewer.IsVisible);
            toggle.IsChecked = true;
            toggle.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.True(viewer.IsVisible);
            Assert.False(pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn).IsVisible);
            for (var i = 0; i < 100 && viewer.Canvas.Model is null; i++)
                await Task.Delay(20, TestContext.Current.CancellationToken);
            Assert.Equal(GeometryStatus.Ready, viewer.Canvas.Model!.Status);
            Assert.Single(viewer.Canvas.Model.Features);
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
    public async Task PreviewPane_TruncatedValue_ShowsHeadNoticeAndIsReadOnly()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = "SELECT replace(hex(zeroblob(75000)), '0', 'k') AS t;" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            var pane = new CellPreviewPanel();
            pane.Attach(result.Preview);

            result.Selection!.SelectCell(0, 0, false);

            var preview = result.Preview!;
            Assert.True(preview.IsTruncated);
            var box = pane.GetLogicalDescendants().OfType<TextBox>().Single();
            Assert.Equal(preview.Text, box.Text);
            Assert.Equal(CellPreviewViewModel.MaxShownChars, box.Text!.Length);
            Assert.True(box.IsReadOnly);
            var texts = pane.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.IsVisible).Select(t => t.Text).ToArray();
            Assert.Contains(preview.Notice, texts);
            var buttons = pane.GetLogicalDescendants().OfType<Button>().ToArray();
            Assert.Contains(buttons, b => b.IsVisible && b.IsEnabled && (string?)b.Content == UiText.Get("preview.showAll"));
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
    public async Task PreviewPane_BinaryValues_ShowTheImageForAPictureAndTheHexDumpOtherwise()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            const string Png = "89504E470D0A1A0A0000000D49484452000000010000000108060000001F15C4890000000D4944415478DA63F8CFC0F01F0005000201A5F645400000000049454E44AE426082";
            var editor = new AvaloniaSqlEditor { Text = $"SELECT X'{Png}' AS pic, X'00010203FF' AS raw;" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            var pane = new CellPreviewPanel();
            pane.Attach(result.Preview);

            result.Selection!.SelectCell(0, 1, false);
            var viewer = pane.GetLogicalDescendants().OfType<BinaryViewer>().Single();
            var hex = viewer.GetLogicalDescendants().OfType<ListBox>().Single();
            var box = pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
            Assert.True(viewer.IsVisible);
            Assert.False(box.IsVisible);
            Assert.True(hex.IsVisible);
            Assert.Equal(1, hex.ItemCount);
            var image = viewer.GetLogicalDescendants().OfType<Image>().Single();
            Assert.False(image.IsEffectivelyVisible);

            result.Selection!.SelectCell(0, 0, false);
            Assert.True(result.Preview!.Binary!.IsImage);
            // The picture shows, or a decoder that cannot read it falls back to the hex dump and says so.
            Assert.True(image.IsEffectivelyVisible != hex.IsVisible);
            Assert.Equal(image.IsEffectivelyVisible, image.Source is not null);
            if (!image.IsEffectivelyVisible)
                Assert.Contains(viewer.GetLogicalDescendants().OfType<TextBlock>(), t => t.IsVisible && t.Text?.Contains(UiText.Format("binary.imageFailed", "").Split('{')[0].TrimEnd(), StringComparison.Ordinal) == true);
        }, TestContext.Current.CancellationToken);
        try
        {
            File.Delete(file);
        }
        catch (IOException)
        {
        }
    }

    private static async Task WithPaneAsync(string script, string query, Func<CellPreviewPanel, ResultViewModel, Task> body)
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-preview-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = script };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            await tab.RunCommand.ExecuteAsync(null);
            editor.Text = query;
            await tab.RunCommand.ExecuteAsync(null);
            var result = tab.Results[0];
            var pane = new CellPreviewPanel();
            var window = new Window { Width = 600, Height = 600, Content = pane };
            window.Show();
            try
            {
                pane.Attach(result.Preview);
                await body(pane, result);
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

    private const string DocsScript = "create table docs(id integer primary key, body text); insert into docs(body) values ('{\"name\":\"Ada\",\"tags\":[\"a\",\"b\"]}');";

    [Fact]
    public Task PreviewPane_JsonText_ShowsTheLoomEditorWithTheJsonLanguage() => WithPaneAsync(DocsScript, "select body from docs", async (pane, result) =>
    {
        result.Selection!.SelectCell(0, 0, false);
        await result.Preview!.TreePending;
        result.Preview.ViewMode = JsonViewMode.Text;
        var editor = pane.GetLogicalDescendants().OfType<LoomControl>().Single();
        var box = pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
        Assert.True(editor.IsVisible);
        Assert.Equal("json", editor.LanguageId);
        Assert.Equal(result.Preview.Text.ReplaceLineEndings("\n"), editor.Model.GetValue(EndOfLinePreference.LF));
        Assert.False(box.IsVisible);
        Assert.Equal("", box.Text);
        Assert.Equal(!result.Preview.CanEdit, editor.IsReadOnly);
    });

    [Fact]
    public Task PreviewPane_JsonTextEdit_UpdatesTheModelAndApplyRuns() => WithPaneAsync(DocsScript, "select * from docs", async (pane, result) =>
    {
        result.Selection!.SelectCell(1, 0, false);
        await result.Preview!.TreePending;
        result.Preview.ViewMode = JsonViewMode.Text;
        var editor = pane.GetLogicalDescendants().OfType<LoomControl>().Single();
        Assert.True(result.Preview.CanEdit);
        Assert.False(editor.IsReadOnly);
        var model = editor.Model;
        var text = model.GetValue(EndOfLinePreference.LF);
        var at = text.IndexOf("Ada", StringComparison.Ordinal);
        model.ApplyEdits([new LoomEdit(new LoomRange(model.GetPositionAt(at), model.GetPositionAt(at + 3)), "Grace")]);
        for (var i = 0; i < 100 && !result.Preview.IsDirty; i++)
            await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Contains("Grace", result.Preview.Text, StringComparison.Ordinal);
        Assert.True(result.Preview.IsDirty);
        Assert.True(result.Preview.ApplyCommand.CanExecute(null));
        Assert.Contains("Grace", editor.Model.GetValue(EndOfLinePreference.LF), StringComparison.Ordinal);
    });

    [Fact]
    public Task PreviewPane_TruncatedOrPlainValue_KeepsTheTextBox() => WithPaneAsync(
        "create table t(a text);",
        "select replace(hex(zeroblob(600)), '0', 'p') as plain, '[' || group_concat('\"' || hex(zeroblob(8)) || '\"') || ']' as big from (with recursive n(i) as (select 1 union all select i + 1 from n where i < 60000) select i from n)",
        async (pane, result) =>
        {
            var box = pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
            result.Selection!.SelectCell(0, 0, false);
            Assert.True(box.IsVisible);
            Assert.Equal(result.Preview!.Text, box.Text);
            Assert.DoesNotContain(pane.GetLogicalDescendants().OfType<LoomControl>(), e => e.IsVisible);

            result.Selection.SelectCell(1, 0, false);
            await result.Preview.TreePending;
            Assert.False(result.Preview.UseHighlightedText);
            result.Preview.ViewMode = JsonViewMode.Text;
            Assert.True(box.IsVisible);
            Assert.Equal(result.Preview.Text, box.Text);
            Assert.DoesNotContain(pane.GetLogicalDescendants().OfType<LoomControl>(), e => e.IsVisible);
        });

    [Fact]
    public Task PreviewPane_WrapSwitch_SetsWordWrapAndTextWrapping() => WithPaneAsync(DocsScript, "select body from docs", async (pane, result) =>
    {
        result.Selection!.SelectCell(0, 0, false);
        await result.Preview!.TreePending;
        result.Preview.ViewMode = JsonViewMode.Text;
        var wrap = pane.GetLogicalDescendants().OfType<ToggleButton>().Single(b => b.Content as string == CellPreviewViewModel.WrapLabel);
        var editor = pane.GetLogicalDescendants().OfType<LoomControl>().Single();
        var box = pane.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
        Assert.True(wrap.IsVisible);
        wrap.IsChecked = true;
        wrap.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.True(result.Preview.WrapLines);
        Assert.NotEqual(global::LoomEditor.Avalonia.Controls.EditorWordWrap.Off, editor.WordWrap);
        Assert.Equal(global::Avalonia.Media.TextWrapping.Wrap, box.TextWrapping);
    });
}
