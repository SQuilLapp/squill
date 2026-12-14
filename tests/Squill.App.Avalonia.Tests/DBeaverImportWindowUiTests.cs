using Avalonia.Controls;
using Avalonia.Input;
using Squill.App.Avalonia.Views;
using Squill.Core;
using Squill.Platform.Import.DBeaver;
using Squill.Platform.Profiles;
using Squill.Presentation.Connections;
using Xunit;

namespace Squill.App.Avalonia.Tests;

[Collection("Headless")]
public sealed class DBeaverImportWindowUiTests
{
    private sealed class Store : IProfileStore
    {
        public List<ConnectionProfile> Saved { get; } = [];

        public ValueTask<IReadOnlyList<ConnectionProfile>> ListAsync(CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<ConnectionProfile>>(Saved);

        public ValueTask SaveAsync(ConnectionProfile profile, string? password, string? sshSecret, CancellationToken ct)
        {
            Saved.Add(profile);
            return ValueTask.CompletedTask;
        }

        public ValueTask DeleteAsync(Guid id, CancellationToken ct) => ValueTask.CompletedTask;

        public ValueTask<string?> GetPasswordAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<string?>(null);

        public ValueTask<string?> GetSshSecretAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<string?>(null);
    }

    private static DBeaverImportEntry Entry(string name) =>
        new(name, name, new ConnectionProfile(Guid.NewGuid(), name, DatabaseDialect.Sqlite, null, null, null, null, $"{name}.db", null), [], null);

    [Fact]
    public async Task The_window_lists_the_rows_disables_Import_at_zero_and_Enter_does_not_import()
    {
        await Headless.Session.Dispatch(() =>
        {
            var store = new Store();
            var vm = new DBeaverImportViewModel([Entry("a"), Entry("b"), new DBeaverImportEntry("c", "c", null, [], "driver")], [], store, _ => Task.CompletedTask);
            var window = new DBeaverImportWindow(vm);
            window.Show();
            try
            {
                var boxes = global::Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<CheckBox>().ToList();
                Assert.Equal(3, boxes.Count);
                Assert.Equal(2, vm.SelectedCount);
                Assert.True(window.Import.IsEnabled);

                window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
                Assert.Empty(store.Saved);

                boxes[0].IsChecked = false;
                boxes[1].IsChecked = false;
                Assert.Equal(0, vm.SelectedCount);
                Assert.False(window.Import.IsEnabled);
            }
            finally
            {
                window.Close();
            }
        }, TestContext.Current.CancellationToken);
    }
}
