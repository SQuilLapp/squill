using Avalonia.Controls;
using Avalonia.Input;
using Squill.App.Avalonia.Editors;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Data.Sqlite;
using Squill.Platform.Settings;
using Squill.Platform.Storage;
using Squill.Presentation;
using Squill.Presentation.Query;
using Squill.Presentation.Refactoring;
using Squill.Presentation.Sessions;
using Squill.Sql.Refactoring;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class RenameWindowUiTests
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
    public async Task Enter_refreshes_the_preview_and_only_the_Rename_button_applies()
    {
        var file = Path.Combine(Path.GetTempPath(), $"squill-rename-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            await (await connection.ExecuteAsync("CREATE TABLE people (id INTEGER PRIMARY KEY, name TEXT)", [], CancellationToken.None)).DisposeAsync();
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var session = new ConnectionSession(profile, connection, schema, null);
            var editor = new AvaloniaSqlEditor { Text = "SELECT name FROM people" };
            var dialogs = new Dialogs();
            var tab = new QueryTabViewModel(session, editor, new History(), new Settings(), new UiThreadDispatcher(), dialogs) { Title = "Q1" };
            var vm = new RenameRefactoringViewModel(session, RenameTarget.ForTable(null, "people"), [new OpenTabsRenameSource([tab])], dialogs);
            var window = new RenameWindow(vm);
            window.Show();
            try
            {
                Assert.False(window.Apply.IsEnabled);
                window.NameBox.Text = "person";
                window.NameBox.Focus();

                // Enter in the name box refreshes the preview and never applies.
                window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                await window.RefreshAsync();
                Assert.NotEmpty(window.Preview.Items);
                Assert.True(window.Apply.IsEnabled);
                Assert.False(vm.IsApplied);
                Assert.Equal("SELECT name FROM people", editor.Text);

                await window.ApplyAsync();
                Assert.True(vm.IsApplied);
                Assert.Equal("SELECT name FROM person", editor.Text);
                Assert.False(window.Apply.IsEnabled);
                Assert.NotEmpty(window.Summary.Text ?? "");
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
}
