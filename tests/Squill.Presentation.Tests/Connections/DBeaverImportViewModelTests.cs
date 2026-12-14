using System.Text;
using Squill.Core;
using Squill.Data;
using Squill.Platform.Import.DBeaver;
using Squill.Platform.Profiles;
using Squill.Presentation.Connections;
using Squill.Presentation.Localization;
using Xunit;

namespace Squill.Presentation.Tests.Connections;

public sealed class DBeaverImportViewModelTests : IDisposable
{
    private readonly Store _store = new();
    private readonly FakeDialogService _dialogs = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("dbeaver-vm").FullName;
    private int _reloads;

    public void Dispose() => Directory.Delete(_dir, true);

    private static ConnectionProfile Pg(string name, string host = "db") =>
        new(Guid.NewGuid(), name, DatabaseDialect.PostgreSql, host, 5432, "app", null, null, null, PasswordSource: PasswordSource.Ask);

    private static DBeaverImportEntry Mapped(ConnectionProfile p, params string[] notes) => new(p.Name, p.Name, p, notes, null);

    private static DBeaverImportEntry Unmapped() =>
        new("x", "Mongo", null, ["provider:mongo", "driver:m"], DBeaverImportCodes.UnsupportedDriver);

    private DBeaverImportViewModel Vm(IReadOnlyList<DBeaverImportEntry> entries, params ConnectionProfile[] existing) =>
        new(entries, existing, _store, _ => { _reloads++; return Task.CompletedTask; });

    [Fact]
    public void Rows_DefaultSelection_AndStatuses()
    {
        var vm = Vm([Mapped(Pg("A")), Mapped(Pg("B", "other")), Unmapped()], Pg("Old"));

        Assert.Equal([false, true, false], vm.Rows.Select(r => r.IsSelected));
        Assert.Equal(1, vm.SelectedCount);
    }

    [Fact]
    public void Duplicate_IsNotSelected_ButSelectable_AndImportedAsRenamedCopy()
    {
        var vm = Vm([Mapped(Pg("A", "DB"))], Pg("Old", "db"));
        var row = vm.Rows[0];

        Assert.False(row.IsSelected);
        Assert.Equal(UiText.Get("connections.importDBeaver.status.exists"), row.Status);
        row.IsSelected = true;
        vm.ImportCommand.Execute(null);

        Assert.Equal(UiText.Format("connections.importDBeaver.copyName", "A"), Assert.Single(_store.Saved).Name);
    }

    [Fact]
    public void Unmapped_CannotBeSelected_AndHasReason()
    {
        var vm = Vm([Unmapped()]);

        Assert.False(vm.Rows[0].CanSelect);
        vm.Rows[0].IsSelected = true;
        Assert.Equal(0, vm.SelectedCount);
        Assert.False(vm.ImportCommand.CanExecute(null));
        Assert.Contains(UiText.Get("connections.importDBeaver.code.unsupportedDriver"), vm.Rows[0].Notes);
        Assert.Contains("mongo", vm.Rows[0].Notes);
    }

    [Fact]
    public async Task Import_SavesOnlySelected_WithoutSecrets_ReloadsAndReports()
    {
        var vm = Vm([Mapped(Pg("A"), DBeaverImportCodes.PasswordNotImported), Mapped(Pg("B")), Unmapped()]);
        vm.Rows[1].IsSelected = false;

        await vm.ImportCommand.ExecuteAsync(null);

        var saved = Assert.Single(_store.Saved);
        Assert.Equal("A", saved.Name);
        Assert.Null(saved.Password);
        Assert.Null(saved.Secret);
        Assert.Equal(1, _reloads);
        Assert.Equal(UiText.FormatPlural("connections.importDBeaver.result", 1, 2), vm.Result);
        Assert.False(vm.ImportCommand.CanExecute(null));
    }

    [Fact]
    public void Import_NothingSelected_CannotExecute() =>
        Assert.False(Vm([Unmapped()]).ImportCommand.CanExecute(null));

    [Fact]
    public void Cancel_RaisesCloseRequested()
    {
        var vm = Vm([Mapped(Pg("A"))]);
        var raised = false;
        vm.CloseRequested += (_, _) => raised = true;

        vm.CancelCommand.Execute(null);

        Assert.True(raised);
        Assert.Empty(_store.Saved);
    }

    private ConnectionListViewModel List() => new(_store, new ProviderRegistry(), _dialogs);

    [Fact]
    public async Task Command_PickerCancelled_DoesNothing()
    {
        await List().ImportDBeaverCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.DBeaverImports);
        Assert.Empty(_dialogs.Errors);
    }

    [Fact]
    public async Task Command_InvalidFile_ShowsError()
    {
        var path = Path.Combine(_dir, "bad.json");
        await File.WriteAllTextAsync(path, "not json", TestContext.Current.CancellationToken);
        _dialogs.OpenFileResult = path;

        await List().ImportDBeaverCommand.ExecuteAsync(null);

        Assert.Equal(UiText.Get("connections.importDBeaver.code.invalidFile"), Assert.Single(_dialogs.Errors).Message);
        Assert.Empty(_dialogs.DBeaverImports);
    }

    [Fact]
    public async Task Command_EmptyFile_ShowsEmptyMessage()
    {
        var path = Path.Combine(_dir, "data-sources.json");
        await File.WriteAllTextAsync(path, "{\"connections\":{}}", TestContext.Current.CancellationToken);
        _dialogs.OpenFileResult = path;

        await List().ImportDBeaverCommand.ExecuteAsync(null);

        Assert.Equal(UiText.Get("connections.importDBeaver.empty"), Assert.Single(_dialogs.Errors).Message);
    }

    [Fact]
    public async Task Command_ValidFile_ShowsPreview()
    {
        var path = Path.Combine(_dir, "data-sources.json");
        await File.WriteAllTextAsync(path, """
            {"connections":{"pg-1":{"provider":"postgresql","driver":"postgres-jdbc","name":"Main","configuration":{"host":"h","port":"5432","database":"d"}}}}
            """, Encoding.UTF8, TestContext.Current.CancellationToken);
        _dialogs.OpenFileResult = path;

        await List().ImportDBeaverCommand.ExecuteAsync(null);

        var vm = Assert.Single(_dialogs.DBeaverImports);
        Assert.Equal("Main", Assert.Single(vm.Rows).Name);
    }

    private sealed class Store : IProfileStore
    {
        public List<(string Name, string? Password, string? Secret)> Saved { get; } = [];

        public ValueTask<IReadOnlyList<ConnectionProfile>> ListAsync(CancellationToken ct) => ValueTask.FromResult<IReadOnlyList<ConnectionProfile>>([]);

        public ValueTask SaveAsync(ConnectionProfile profile, string? password, string? sshSecret, CancellationToken ct)
        {
            Saved.Add((profile.Name, password, sshSecret));
            return ValueTask.CompletedTask;
        }

        public ValueTask DeleteAsync(Guid id, CancellationToken ct) => ValueTask.CompletedTask;

        public ValueTask<string?> GetPasswordAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<string?>(null);

        public ValueTask<string?> GetSshSecretAsync(Guid id, CancellationToken ct) => ValueTask.FromResult<string?>(null);
    }
}
