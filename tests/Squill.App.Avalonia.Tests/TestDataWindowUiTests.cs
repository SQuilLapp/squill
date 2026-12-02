using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Data;
using Squill.Presentation.Localization;
using Squill.Presentation.Sessions;
using Squill.Presentation.TestData;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class TestDataWindowUiTests
{
    private static readonly TableInfo Items = new("public", "items", TableKind.Table,
        [new("id", "bigint", false, true, null, IsAutoIncrement: true), new("name", "varchar(20)", true, false, null)], [], []);

    private sealed class Reader : IResultReader
    {
        public IReadOnlyList<ColumnInfo> Columns => [];
        public long RecordsAffected => 1;
        public ValueTask<object?[][]?> ReadBatchAsync(int maxRows, CancellationToken cancellationToken) => ValueTask.FromResult<object?[][]?>(null);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class Conn : IDatabaseConnection
    {
        public string ServerVersion => "1";
        public ValueTask<IResultReader> ExecuteAsync(string sql, IReadOnlyList<QueryParameter> parameters, CancellationToken cancellationToken) => ValueTask.FromResult<IResultReader>(new Reader());
        public ValueTask<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken) => ValueTask.FromResult<IReadOnlyList<string>>([]);
        public ValueTask<SchemaSnapshot> ReadSchemaAsync(CancellationToken cancellationToken) => ValueTask.FromResult(SchemaSnapshot.Empty);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public Task Window_listsEveryColumnWithStringGeneratorCombosAndShowsAPreview() =>
        Headless.Session.Dispatch(async () =>
        {
            using var _ = UiText.Override(UiLanguage.English);
            var session = new ConnectionSession(new ConnectionProfile(Guid.NewGuid(), "dev", DatabaseDialect.PostgreSql, "h", 1, "db", "u", null, null, ConnectionEnvironment.Development), new Conn(), new SchemaSnapshot("public", [Items]), null);
            using var vm = new TestDataViewModel(session, Items, new Dialogs());
            var window = new TestDataWindow(vm);
            window.Show();
            try
            {
                await vm.RefreshPreviewAsync();
                Dispatcher.UIThread.RunJobs();
                var combos = window.GetVisualDescendants().OfType<ComboBox>().ToList();
                Assert.Equal(2, combos.Count);
                Assert.All(combos, c => Assert.All(c.Items, item => Assert.IsType<string>(item)));
                Assert.False(combos[0].IsEnabled);
                Assert.True(combos[1].IsEnabled);
                Assert.Equal(["name"], vm.PreviewHeaders);
                Assert.Equal(10, vm.PreviewRows.Count);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
}
