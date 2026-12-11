using Squill.Core;
using Squill.Platform.Profiles;
using Squill.Platform.Secrets;
using Xunit;

namespace Squill.Platform.Tests;

public sealed class JsonProfileStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "squill-tests-" + Guid.NewGuid().ToString("N"));
    private readonly InMemorySecretStore _secrets = new();
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private JsonProfileStore NewStore() => new(new AppPaths(_dir), _secrets);

    private static ConnectionProfile Profile(string name = "p") =>
        new(Guid.NewGuid(), name, DatabaseDialect.PostgreSql, "localhost", 5432, "db", "user", null, null);

    [Fact(Skip = DpapiSecretStoreTests.SkipReason, SkipUnless = nameof(DpapiSecretStoreTests.IsWindows), SkipType = typeof(DpapiSecretStoreTests))]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task SaveAsync_ThenDeleteAsync_OnFreshDataFolderWithDpapi_DoNotThrow()
    {
        var store = new JsonProfileStore(new AppPaths(_dir), new DpapiSecretStore(Path.Combine(_dir, "secrets")));
        var profile = Profile();

        await store.SaveAsync(profile, "", "", _ct);
        await store.DeleteAsync(profile.Id, _ct);
    }

    [Fact]
    public async Task SaveAsync_ThenList_RoundTripsProfileAndSecrets()
    {
        var profile = Profile();
        await NewStore().SaveAsync(profile, "pw", "ssh", _ct);

        var store = NewStore();
        Assert.Equal([profile], await store.ListAsync(_ct));
        Assert.Equal("pw", await store.GetPasswordAsync(profile.Id, _ct));
        Assert.Equal("ssh", await store.GetSshSecretAsync(profile.Id, _ct));
    }

    [Fact]
    public async Task SaveAsync_InformixProfile_RoundTrips()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "ifx", DatabaseDialect.Informix, "localhost", 9089, "sysmaster", "informix", null, null);
        await NewStore().SaveAsync(profile, "pw", null, _ct);

        Assert.Equal([profile], await NewStore().ListAsync(_ct));
    }

    [Fact]
    public async Task SaveAsync_ClickHouseProfile_RoundTrips()
    {
        var profile = new ConnectionProfile(Guid.NewGuid(), "ch", DatabaseDialect.ClickHouse, "localhost", 8123, "default", "default", null, null);
        await NewStore().SaveAsync(profile, "pw", null, _ct);

        Assert.Equal([profile], await NewStore().ListAsync(_ct));
    }

    [Fact]
    public async Task ListAsync_FileFromPreviousVersion_LoadsWithDefaults()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "profiles.json"),
            """[{"id":"01234567-89ab-cdef-0123-456789abcdef","name":"old","dialect":"Sqlite","filePath":"a.db"}]""", _ct);

        var profile = Assert.Single(await NewStore().ListAsync(_ct));
        Assert.Equal(ConnectionEnvironment.None, profile.Environment);
        Assert.Null(profile.Folder);
    }

    [Fact]
    public async Task SaveAsync_EnvironmentAndFolder_RoundTrip()
    {
        var profile = Profile() with { Environment = ConnectionEnvironment.Staging, Folder = "Team" };
        await NewStore().SaveAsync(profile, null, null, _ct);

        Assert.Equal([profile], await NewStore().ListAsync(_ct));
    }

    [Fact]
    public async Task SaveAsync_ExistingProfile_ReplacesItAndNullKeepsSecretEmptyDeletesIt()
    {
        var store = NewStore();
        var profile = Profile("old");
        await store.SaveAsync(profile, "pw", "ssh", _ct);
        await store.SaveAsync(profile with { Name = "new" }, null, "", _ct);

        Assert.Equal("new", Assert.Single(await store.ListAsync(_ct)).Name);
        Assert.Equal("pw", await store.GetPasswordAsync(profile.Id, _ct));
        Assert.Null(await store.GetSshSecretAsync(profile.Id, _ct));
    }

    [Fact]
    public async Task DeleteAsync_RemovesProfileAndBothSecrets()
    {
        var store = NewStore();
        var profile = Profile();
        await store.SaveAsync(profile, "pw", "ssh", _ct);
        await store.DeleteAsync(profile.Id, _ct);

        Assert.Empty(await store.ListAsync(_ct));
        Assert.Null(await store.GetPasswordAsync(profile.Id, _ct));
        Assert.Null(await store.GetSshSecretAsync(profile.Id, _ct));
    }

    [Fact]
    public async Task ListAsync_CorruptFile_RenamesItAndReturnsEmpty()
    {
        Directory.CreateDirectory(_dir);
        await File.WriteAllTextAsync(Path.Combine(_dir, "profiles.json"), "{ not json", _ct);

        Assert.Empty(await NewStore().ListAsync(_ct));
        Assert.True(File.Exists(Path.Combine(_dir, "profiles.json.bad")));
        Assert.False(File.Exists(Path.Combine(_dir, "profiles.json")));
    }

    [Fact]
    public async Task SaveAsync_WithPassword_DoesNotWritePasswordToFile()
    {
        await NewStore().SaveAsync(Profile(), "s3cret-pw", "s3cret-ssh", _ct);

        var text = await File.ReadAllTextAsync(Path.Combine(_dir, "profiles.json"), _ct);
        Assert.DoesNotContain("s3cret", text);
        Assert.False(File.Exists(Path.Combine(_dir, "profiles.json.tmp")));
    }

    [Fact]
    public async Task Proxy_RoundTripsInTheFile_AndItsPasswordOnlyInTheSecretStore()
    {
        var profile = Profile() with { Proxy = new ProxySettings(ProxyKind.HttpConnect, "proxy.corp", 3128, "me") };
        var store = NewStore();
        await store.SaveAsync(profile, null, null, _ct);
        await store.SaveProxySecretAsync(profile.Id, "px-s3cret", _ct);

        Assert.Equal([profile], await NewStore().ListAsync(_ct));
        Assert.Equal("px-s3cret", await store.GetProxySecretAsync(profile.Id, _ct));
        Assert.DoesNotContain("px-s3cret", await File.ReadAllTextAsync(Path.Combine(_dir, "profiles.json"), _ct));

        await store.DeleteAsync(profile.Id, _ct);
        Assert.Null(await store.GetProxySecretAsync(profile.Id, _ct));
    }

    [Fact]
    public void Combine_CreatesDirectory()
    {
        var path = new AppPaths(_dir).Combine("sub", "f.json");

        Assert.Equal(Path.Combine(_dir, "sub", "f.json"), path);
        Assert.True(Directory.Exists(Path.Combine(_dir, "sub")));
    }
}
