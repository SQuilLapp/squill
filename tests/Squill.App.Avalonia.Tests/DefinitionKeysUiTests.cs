using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Services;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Query;
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class DefinitionKeysUiTests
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

    private static KeyEventArgs Press(Key key, KeyModifiers modifiers) =>
        new() { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };

    [Fact]
    public async Task F12_ShiftF12_AndEsc_OnTheEditorHost_RunTheNavigationCommands()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-defkeys-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = "WITH c AS (SELECT 1 AS x) SELECT x FROM c" };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            var view = new QueryTabView { DataContext = tab };
            var window = new Window { Width = 900, Height = 500, Content = view };
            window.Show();
            try
            {
                var host = view.FindControl<Border>("EditorHost")!;
                editor.CaretOffset = editor.Text.LastIndexOf('c');

                // F12 on the CTE name in FROM moves the caret to its declaration.
                var f12 = Press(Key.F12, KeyModifiers.None);
                host.RaiseEvent(f12);
                Assert.True(f12.Handled);
                Assert.Equal(editor.Text.IndexOf('c'), editor.CaretOffset);

                // Shift+F12 lists the usages in the result area.
                editor.CaretOffset = editor.Text.IndexOf('c');
                var shiftF12 = Press(Key.F12, KeyModifiers.Shift);
                host.RaiseEvent(shiftF12);
                Assert.True(shiftF12.Handled);
                Assert.NotEmpty(tab.Results);

                // Esc clears the highlights and is left to the window and the editor.
                var esc = Press(Key.Escape, KeyModifiers.None);
                host.RaiseEvent(esc);
                Assert.False(esc.Handled);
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
    public async Task SetHighlights_IgnoresOutOfRangeAndCapsTheLayer()
    {
        Assert.Null(await Record.ExceptionAsync(() => Headless.Session.Dispatch(() =>
        {
            var editor = new AvaloniaSqlEditor { Text = new string('a', 5000) };
            var ranges = Enumerable.Range(0, 2000).Select(i => new TextRange(i, 1)).Append(new TextRange(9000, 1)).ToList();

            editor.SetHighlights(ranges);
            editor.SetHighlights([]);
        }, TestContext.Current.CancellationToken)));
    }
}
