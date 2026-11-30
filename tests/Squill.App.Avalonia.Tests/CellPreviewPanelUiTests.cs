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
using Xunit;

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
            Assert.True(box.IsVisible);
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
}
