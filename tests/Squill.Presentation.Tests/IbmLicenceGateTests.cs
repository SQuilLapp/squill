using Squill.Core;
using Squill.Data;
using Squill.Platform;
using Squill.Platform.Lifecycle;
using Squill.Presentation.Licensing;
using Xunit;

namespace Squill.Presentation.Tests;

public sealed class IbmLicenceGateTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("squill-licence-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string WriteLicence(string text)
    {
        var path = Path.Combine(_dir, "Lic_en.txt");
        File.WriteAllText(path, text);
        return path;
    }

    private sealed class Dialogs(bool accept) : IDialogService
    {
        public int Shown;
        public string? Text;

        public ValueTask<bool> ConfirmLicenceAsync(string title, string text)
        {
            Shown++;
            Text = text;
            return ValueTask.FromResult(accept);
        }

        public ValueTask<bool> ConfirmAsync(string title, string message) => throw new NotSupportedException();
        public ValueTask<string?> PromptAsync(string title, string message, string? initial) => throw new NotSupportedException();
        public ValueTask<string?> PickSaveFileAsync(string suggestedName, string extension) => throw new NotSupportedException();
        public ValueTask ShowErrorAsync(string title, string message) => throw new NotSupportedException();
        public ValueTask<bool> ConfirmSshHostKeyAsync(Squill.Platform.Ssh.SshHostKeyRequest request) => throw new NotSupportedException();
        public ValueTask<Squill.Presentation.Safety.ProductionConfirmationResult> ConfirmProductionAsync(Squill.Presentation.Safety.ProductionConfirmationRequest request) => throw new NotSupportedException();
        public ValueTask<Squill.Presentation.Safety.TransactionChoice> AskTransactionAsync(Squill.Presentation.Safety.TransactionCloseRequest request) => throw new NotSupportedException();
    }

    private sealed class Inner : IDatabaseProvider
    {
        public int Opened;
        public DatabaseDialect Dialect => DatabaseDialect.Informix;

        public ValueTask<IDatabaseConnection> OpenAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken)
        {
            Opened++;
            return ValueTask.FromResult<IDatabaseConnection>(null!);
        }
    }

    private InstallStateStore Store() => new(new AppPaths(_dir));

    [Fact]
    public async Task Decline_BlocksTheConnectionAndStoresNothing()
    {
        var dialogs = new Dialogs(accept: false);
        var inner = new Inner();
        var store = Store();
        var provider = new IbmLicenceGatedProvider(inner, new IbmLicenceGate(store, "1.0.0", dialogs, WriteLicence("IBM text")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.OpenAsync(null!, null, TestContext.Current.CancellationToken).AsTask());

        Assert.Equal(0, inner.Opened);
        Assert.Equal("IBM text", dialogs.Text);
        Assert.Null(store.Load());
    }

    [Fact]
    public async Task Accept_OpensAndAsksOnlyOnce_AndSurvivesARunRecord()
    {
        var dialogs = new Dialogs(accept: true);
        var inner = new Inner();
        var path = WriteLicence("IBM text");
        var provider = new IbmLicenceGatedProvider(inner, new IbmLicenceGate(Store(), "1.0.0", dialogs, path));

        await provider.OpenAsync(null!, null, TestContext.Current.CancellationToken);
        Store().Record("1.1.0"); // an update must keep the acceptance
        await new IbmLicenceGatedProvider(inner, new IbmLicenceGate(Store(), "1.1.0", dialogs, path)).OpenAsync(null!, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, dialogs.Shown);
        Assert.Equal(2, inner.Opened);
        Assert.Equal("1.1.0", Store().Load()!.LastRunVersion);
    }

    [Fact]
    public async Task ChangedLicenceText_IsShownAgain()
    {
        var dialogs = new Dialogs(accept: true);
        var path = WriteLicence("v1");
        await new IbmLicenceGate(Store(), "1.0.0", dialogs, path).EnsureAcceptedAsync();
        WriteLicence("v2");

        await new IbmLicenceGate(Store(), "1.0.0", dialogs, path).EnsureAcceptedAsync();

        Assert.Equal(2, dialogs.Shown);
    }

    [Fact]
    public async Task MissingLicenceFile_Throws() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() => new IbmLicenceGate(Store(), "1.0.0", new Dialogs(true), Path.Combine(_dir, "none")).EnsureAcceptedAsync().AsTask());
}
