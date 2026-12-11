using Xunit;
using System.IO.Compression;
using System.Text;
using Squill.Core;
using Squill.Platform.Import.DBeaver;

namespace Squill.Platform.Tests.Import.DBeaver;

// Hand-written fixtures following the documented data-sources.json shape; not verified against a real DBeaver export.
public sealed class DBeaverProfileReaderTests
{
    private const string Json = """
    {
      "folders": { "work": {}, "work/eu": {} },
      "connections": {
        "pg": { "provider": "postgresql", "driver": "postgres-jdbc", "name": "Pg", "save-password": true, "folder": "work/eu",
          "configuration": { "host": "h1", "port": "5433", "database": "d1", "user": "u1", "type": "prod",
            "properties": { "sslmode": "require" }, "bootstrap": { "initQueries": ["select 1"] } } },
        "my": { "provider": "mysql", "driver": "mysql8", "name": "My", "configuration": { "host": "h2", "port": 3307, "type": "test" } },
        "maria": { "provider": "mysql", "driver": "mariaDB", "name": "Maria", "configuration": { "host": "h3", "type": "dev" } },
        "ms": { "provider": "sqlserver", "driver": "microsoft", "name": "Ms", "configuration": { "host": "h4", "port": "abc", "type": "other" } },
        "ora": { "provider": "oracle", "driver": "oracle_thin", "name": "Ora", "configuration": { "host": "h5", "database": "XE" } },
        "lite1": { "provider": "generic", "driver": "sqlite_jdbc", "name": "Lite1", "configuration": { "database": "C:/a.db" } },
        "lite2": { "provider": "generic", "driver": "sqlite_jdbc", "name": "Lite2", "configuration": { "url": "jdbc:sqlite:C:/b.db" } },
        "ifx": { "provider": "generic", "driver": "informix", "name": "Ifx", "configuration": { "host": "h6" } },
        "ssh": { "provider": "postgresql", "driver": "postgres-jdbc", "name": "Ssh", "configuration": { "host": "db", "handlers": {
            "ssh_tunnel": { "enabled": true, "properties": { "host": "jump", "port": 2222, "authType": "PUBLIC_KEY", "keyPath": "/k", "user": "bob" } },
            "socks_proxy": { "enabled": true, "properties": { "socks-host": "px", "socks-port": "1081" } },
            "weird": { "enabled": true, "properties": {} } } } },
        "sshpw": { "provider": "postgresql", "driver": "postgres-jdbc", "name": "SshPw", "configuration": { "host": "db", "handlers": {
            "ssh_tunnel": { "enabled": true, "properties": { "host": "jump", "authType": "PASSWORD" } } } } },
        "bad": { "provider": "postgresql", "driver": 5, "name": ["x"] },
        "junk": 42,
        "mongo": { "provider": "mongodb", "driver": "mongo", "name": "Mongo", "configuration": {} }
      }
    }
    """;

    private static Dictionary<string, DBeaverImportEntry> Load(string json = Json) =>
        DBeaverProfileReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(json)), "data-sources.json").ToDictionary(e => e.SourceId);

    [Fact]
    public void Read_Postgres_MapsFieldsEnvironmentFolderAndNotes()
    {
        DBeaverImportEntry e = Load()["pg"];
        ConnectionProfile p = e.Profile!;
        Assert.Equal(DatabaseDialect.PostgreSql, p.Dialect);
        Assert.Equal(("h1", 5433, "d1", "u1"), (p.Host, p.Port, p.Database, p.UserName));
        Assert.Equal(ConnectionEnvironment.Production, p.Environment);
        Assert.Equal("work/eu", p.Folder);
        Assert.Equal(PasswordSource.Ask, p.PasswordSource);
        Assert.Equal(["bootstrapDropped", "passwordNotImported", "tlsDropped"], e.Notes.Order());
    }

    [Fact]
    public void Read_MySqlAndMariaDb_MapDialectAndNumericPort()
    {
        Dictionary<string, DBeaverImportEntry> r = Load();
        Assert.Equal((DatabaseDialect.MySql, false, 3307, ConnectionEnvironment.Staging), (r["my"].Profile!.Dialect, r["my"].Profile!.MariaDb, r["my"].Profile!.Port, r["my"].Profile!.Environment));
        Assert.True(r["maria"].Profile!.MariaDb);
        Assert.Equal(ConnectionEnvironment.Development, r["maria"].Profile!.Environment);
    }

    [Fact]
    public void Read_SqlServerWithBadPort_HasNullPortAndNoEnvironment()
    {
        ConnectionProfile p = Load()["ms"].Profile!;
        Assert.Equal(DatabaseDialect.SqlServer, p.Dialect);
        Assert.Null(p.Port);
        Assert.Equal(ConnectionEnvironment.None, p.Environment);
    }

    [Fact]
    public void Read_OracleAndInformix_MapDialects()
    {
        Dictionary<string, DBeaverImportEntry> r = Load();
        Assert.Equal(DatabaseDialect.Oracle, r["ora"].Profile!.Dialect);
        Assert.Equal(DatabaseDialect.Informix, r["ifx"].Profile!.Dialect);
    }

    [Fact]
    public void Read_Sqlite_TakesPathFromDatabaseOrUrl()
    {
        Dictionary<string, DBeaverImportEntry> r = Load();
        Assert.Equal("C:/a.db", r["lite1"].Profile!.FilePath);
        Assert.Equal("C:/b.db", r["lite2"].Profile!.FilePath);
        Assert.Null(r["lite1"].Profile!.Database);
    }

    [Fact]
    public void Read_SshAndSocks_MapTunnelProxyAndNoteUnknownHandler()
    {
        DBeaverImportEntry e = Load()["ssh"];
        Assert.Equal(new SshTunnelSettings("jump", 2222, "bob", SshAuthMethod.PrivateKey, "/k"), e.Profile!.Ssh);
        Assert.Equal(new ProxySettings(ProxyKind.Socks5, "px", 1081), e.Profile.Proxy);
        Assert.Equal(["unknownHandler:weird"], e.Notes);
        SshTunnelSettings pw = Load()["sshpw"].Profile!.Ssh!;
        Assert.Equal((SshAuthMethod.Password, 22, null), (pw.AuthMethod, pw.Port, pw.PrivateKeyPath));
    }

    [Fact]
    public void Read_UnknownDriverAndBrokenEntry_AreUnmappedWithReason()
    {
        Dictionary<string, DBeaverImportEntry> r = Load();
        Assert.Null(r["mongo"].Profile);
        Assert.Equal(DBeaverImportCodes.UnsupportedDriver, r["mongo"].UnmappedReason);
        Assert.Equal(["provider:mongodb", "driver:mongo"], r["mongo"].Notes);
        Assert.Equal(DBeaverImportCodes.InvalidEntry, r["junk"].UnmappedReason);
    }

    [Fact]
    public void Read_InvalidJsonOrZip_Throws()
    {
        DBeaverImportException a = Assert.Throws<DBeaverImportException>(() => DBeaverProfileReader.Read(new MemoryStream("nope"u8.ToArray()), "x.json"));
        Assert.Equal(DBeaverImportCodes.InvalidFile, a.Code);
        Assert.Throws<DBeaverImportException>(() => DBeaverProfileReader.Read(new MemoryStream("nope"u8.ToArray()), "x.dbp"));
    }

    [Fact]
    public void Read_Dbp_ReadsDataSourcesAndNeverOpensCredentials()
    {
        using MemoryStream ms = new();
        using (ZipArchive z = new(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(z, "meta.xml", "<meta/>", CompressionLevel.NoCompression);
            Add(z, "projects/Main/.dbeaver/data-sources.json", Json, CompressionLevel.Optimal);
            Add(z, "projects/Main/.dbeaver/data-sources-extra.json", """{"connections":{"x":{"provider":"oracle","driver":"o","name":"X"}}}""", CompressionLevel.Optimal);
            Add(z, "projects/Main/.dbeaver/credentials-config.json", "secret", CompressionLevel.NoCompression);
        }

        // Set an unsupported compression method in the central directory entry of the credentials file: opening it would throw.
        byte[] bytes = ms.ToArray();
        int name = bytes.AsSpan().LastIndexOf("projects/Main/.dbeaver/credentials-config.json"u8);
        Assert.True(name > 46);
        bytes[name - 46 + 10] = 99;
        using (ZipArchive probe = new(new MemoryStream(bytes)))
            Assert.ThrowsAny<Exception>(() => probe.GetEntry("projects/Main/.dbeaver/credentials-config.json")!.Open().ReadByte());

        IReadOnlyList<DBeaverImportEntry> entries = DBeaverProfileReader.Read(new MemoryStream(bytes), "export.dbp");
        Assert.Equal(14, entries.Count);
        Assert.Contains(entries, e => e.SourceId == "x");
    }

    private static void Add(ZipArchive z, string name, string text, CompressionLevel level)
    {
        using Stream s = z.CreateEntry(name, level).Open();
        s.Write(Encoding.UTF8.GetBytes(text));
    }
}
