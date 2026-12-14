using Avalonia.Controls;
using Squill.App.Avalonia.Controls;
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
using Squill.Presentation.Sessions;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class ScriptReportUiTests
{
    private const string Script = "SELECT 1;\nSELECT 2;\nSELEC 3;\nSELECT 4;";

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

    private static async Task WithViewAsync(Func<QueryTabView, QueryTabViewModel, AvaloniaSqlEditor, Task> body)
    {
        using var _ = UiText.Override(UiLanguage.English);
        var file = Path.Combine(Path.GetTempPath(), $"squill-script-{Guid.NewGuid():N}.db");
        await Headless.Session.Dispatch(async () =>
        {
            var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.Sqlite, null, null, null, null, file, null);
            await using var connection = await new SqliteDatabaseProvider().OpenAsync(profile, null, CancellationToken.None);
            var schema = await connection.ReadSchemaAsync(CancellationToken.None);
            var editor = new AvaloniaSqlEditor { Text = Script };
            var tab = new QueryTabViewModel(new ConnectionSession(profile, connection, schema, null), editor, new History(), new Settings(), new UiThreadDispatcher(), new Dialogs());
            var view = new QueryTabView { DataContext = tab };
            var window = new Window { Width = 900, Height = 500, Content = view };
            window.Show();
            try
            {
                await body(view, tab, editor);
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
    public Task ScriptButton_IsASplitButton_WhoseMenuChecksThePolicyOfTheTab() => WithViewAsync((view, tab, _) =>
    {
        var button = view.FindControl<SplitButton>("ScriptButton")!;
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(["On error", "Stop", "Continue", "Ask"], items.Select(i => i.Header).ToArray());
        Assert.True(items[1].IsChecked);

        tab.SetScriptPolicyCommand.Execute(ScriptRunPolicy.Ask);

        menu.Hide();
        menu.ShowAt(button);
        Assert.True(menu.Items.OfType<MenuItem>().Last().IsChecked);
        return Task.CompletedTask;
    });

    [Fact]
    public Task ContinuePolicy_ShowsOneRowPerStatement_AndAClickSelectsItInTheEditor() => WithViewAsync(async (view, tab, editor) =>
    {
        tab.SetScriptPolicyCommand.Execute(ScriptRunPolicy.Continue);

        await tab.RunAllCommand.ExecuteAsync(null);

        var report = view.FindControl<ScriptReportView>("Report")!;
        Assert.True(report.IsVisible);
        Assert.False(view.FindControl<Control>("ResultGrid")!.IsVisible);
        var rows = tab.SelectedResult!.Report!.Rows;
        Assert.Equal(4, rows.Count);
        Assert.Equal(ScriptStatementStatus.Failed, rows[2].Status);
        Assert.Equal(4, report.Rows.Count);

        tab.SelectedResult.Report.SelectRow(rows[2]);

        Assert.Equal(rows[2].Span, editor.Selection);
    });

    [Fact]
    public Task StopPolicy_SkipsTheStatementsAfterTheError() => WithViewAsync(async (_, tab, _) =>
    {
        await tab.RunAllCommand.ExecuteAsync(null);

        var rows = tab.SelectedResult!.Report!.Rows;
        Assert.Equal(ScriptStatementStatus.Failed, rows[2].Status);
        Assert.Equal(ScriptStatementStatus.Skipped, rows[3].Status);
    });

    [Fact]
    public Task AskWindow_EnterAndTheStopButtonAreTheDefaultAnswer() => WithViewAsync((_, _, _) =>
    {
        var window = new ScriptErrorWindow("SELEC 3;", "syntax error");
        window.Show();
        try
        {
            Assert.True(window.Stop.IsDefault);
            Assert.True(window.Stop.IsCancel);
            Assert.Equal(ScriptErrorChoice.Stop, window.Choice);
            Assert.Equal(["Continue, don't ask again", "Continue", "Stop"], new[] { window.ContinueAlways, window.Continue, window.Stop }.Select(b => (string?)b.Content).ToArray());
        }
        finally
        {
            window.Close();
        }

        return Task.CompletedTask;
    });
}
