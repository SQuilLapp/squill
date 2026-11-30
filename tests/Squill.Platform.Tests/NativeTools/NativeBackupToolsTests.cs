using Squill.Core;
using Squill.Platform.NativeTools;
using Xunit;

namespace Squill.Platform.Tests.NativeTools;

public sealed class NativeBackupToolsTests
{
    private const string Secret = "s3cret";

    private static ConnectionProfile Profile(DatabaseDialect dialect) =>
        new(Guid.NewGuid(), "p", dialect, "db.local", 1234, "shop", "alice", null, null);

    [Fact]
    public void PostgresBackup_UsesTheCustomFormat_AndTheEnvironmentForThePassword()
    {
        var command = NativeBackupTools.BuildBackup(Profile(DatabaseDialect.PostgreSql), Secret, null, "/bin/pg_dump", "out.dump", BackupFormat.Custom);

        Assert.Equal("-h db.local -p 1234 -U alice --no-password -Fc -f out.dump -d shop", string.Join(' ', command.Arguments));
        Assert.Equal(Secret, command.Environment["PGPASSWORD"]);
        Assert.DoesNotContain(command.Arguments, a => a.Contains(Secret, StringComparison.Ordinal));
    }

    [Fact]
    public void PostgresBackup_PlainFormat_AndTls_AndTunnel()
    {
        var profile = Profile(DatabaseDialect.PostgreSql) with { Tls = TlsMode.VerifyFull };

        var command = NativeBackupTools.BuildBackup(profile, null, 5555, "pg_dump", "out.sql", BackupFormat.PlainSql);

        Assert.Equal("-h 127.0.0.1 -p 5555 -U alice --no-password -Fp -f out.sql -d shop", string.Join(' ', command.Arguments));
        Assert.Equal("verify-full", command.Environment["PGSSLMODE"]);
        Assert.False(command.Environment.ContainsKey("PGPASSWORD"));
    }

    [Fact]
    public void PostgresRestore_CustomUsesPgRestoreAndPlainUsesPsql()
    {
        var profile = Profile(DatabaseDialect.PostgreSql);

        var custom = NativeBackupTools.BuildRestore(profile, Secret, null, "pg_restore", "in.dump", BackupFormat.Custom);
        var plain = NativeBackupTools.BuildRestore(profile, Secret, null, "psql", "in.sql", BackupFormat.PlainSql);

        Assert.Equal("-h db.local -p 1234 -U alice --no-password --clean --if-exists -d shop in.dump", string.Join(' ', custom.Arguments));
        Assert.Equal("-h db.local -p 1234 -U alice --no-password -v ON_ERROR_STOP=1 -d shop -f in.sql", string.Join(' ', plain.Arguments));
        Assert.Equal(Secret, plain.Environment["PGPASSWORD"]);
    }

    [Fact]
    public void MySqlBackup_IsConsistentAndKeepsRoutinesAndTriggers()
    {
        var command = NativeBackupTools.BuildBackup(Profile(DatabaseDialect.MySql) with { Tls = TlsMode.Require }, Secret, null, "mysqldump", "out.sql", BackupFormat.PlainSql);

        Assert.Equal("-h db.local -P 1234 -u alice --ssl-mode=REQUIRED --single-transaction --routines --triggers --result-file=out.sql shop", string.Join(' ', command.Arguments));
        Assert.Equal(Secret, command.Environment["MYSQL_PWD"]);
    }

    [Fact]
    public void MySqlRestore_FeedsTheFileOnStandardInput_AndMariaDbGetsNoSslOption()
    {
        var command = NativeBackupTools.BuildRestore(Profile(DatabaseDialect.MySql) with { MariaDb = true, Tls = TlsMode.Require }, Secret, null, "mysql", "in.sql", BackupFormat.PlainSql);

        Assert.Equal("-h db.local -P 1234 -u alice shop", string.Join(' ', command.Arguments));
        Assert.Equal("in.sql", command.StdinFile);
    }

    [Fact]
    public void EnginesWithoutATool_Throw_AndUseStatements()
    {
        Assert.Throws<NotSupportedException>(() => NativeBackupTools.BuildBackup(Profile(DatabaseDialect.Sqlite), null, null, "x", "f", BackupFormat.Custom));
        Assert.Equal("VACUUM INTO 'C:\\b''k.db'", NativeBackupTools.SqliteBackupSql("C:\\b'k.db"));
        Assert.Equal("BACKUP DATABASE [sh]]op] TO DISK = N'/var/o''x.bak' WITH INIT", NativeBackupTools.SqlServerBackupSql("sh]op", "/var/o'x.bak"));
        Assert.Equal("RESTORE DATABASE [shop] FROM DISK = N'/var/x.bak' WITH REPLACE", NativeBackupTools.SqlServerRestoreSql("shop", "/var/x.bak"));
    }

    [Theory]
    [InlineData("pg_dump (PostgreSQL) 16.2", 16)]
    [InlineData("mysqldump  Ver 8.0.36 for Win64 on x86_64", 8)]
    [InlineData("pg_restore (PostgreSQL) 17.0 (Debian 17.0-1)", 17)]
    public void ParseMajorVersion_ReadsTheFirstNumber(string output, int major) =>
        Assert.Equal(major, NativeBackupTools.ParseMajorVersion(output));

    [Fact]
    public void ParseMajorVersion_WithoutANumber_IsNull() => Assert.Null(NativeBackupTools.ParseMajorVersion("no version"));

    [Fact]
    public void Find_SearchesThePathDirectories()
    {
        var folder = Directory.CreateTempSubdirectory("squill-tools").FullName;
        try
        {
            var exe = Path.Combine(folder, "pg_dump");
            File.WriteAllText(exe, "");

            Assert.Equal(exe, NativeBackupTools.Find("pg_dump", folder, false, folder));
            Assert.Null(NativeBackupTools.Find("mysqldump", folder, false, folder));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task RunAsync_CapturesTheLog()
    {
        var dotnet = NativeBackupTools.Find("dotnet");
        Assert.SkipWhen(dotnet is null, "dotnet is not on PATH.");

        var result = await NativeBackupTools.RunAsync(new NativeToolCommand(dotnet!, ["--version"], new Dictionary<string, string>()), TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.NotNull(NativeBackupTools.ParseMajorVersion(result.Log));
    }

    [Fact]
    public async Task RunAsync_Cancelled_KillsTheProcessAndThrows()
    {
        var sleeper = OperatingSystem.IsWindows()
            ? new NativeToolCommand("ping", ["-n", "30", "127.0.0.1"], new Dictionary<string, string>())
            : new NativeToolCommand("sleep", ["30"], new Dictionary<string, string>());
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        var started = DateTime.UtcNow;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NativeBackupTools.RunAsync(sleeper, cts.Token));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(15));
    }
}
