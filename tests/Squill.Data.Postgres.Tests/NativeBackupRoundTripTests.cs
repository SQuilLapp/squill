using Squill.Core;
using Squill.Platform.NativeTools;
using Xunit;

namespace Squill.Data.Postgres.Tests;

public sealed class NativeBackupRoundTripTests(PostgresFixture server) : IClassFixture<PostgresFixture>
{
    [Fact(Skip = DockerGate.SkipReason, SkipUnless = nameof(DockerGate.Enabled), SkipType = typeof(DockerGate))]
    public async Task PgDumpThenPgRestore_RoundTripsWhenTheToolsAreOnTheHost()
    {
        var dump = NativeBackupTools.Find("pg_dump");
        var restore = NativeBackupTools.Find("pg_restore");
        Assert.SkipWhen(dump is null || restore is null, "pg_dump / pg_restore are not on the host; container tools are not used.");

        var profile = new ConnectionProfile(Guid.NewGuid(), "p", DatabaseDialect.PostgreSql, server.Host, server.Port, PostgresFixture.Database, PostgresFixture.UserName, null, null);
        var file = Path.Combine(Path.GetTempPath(), $"squill-{Guid.NewGuid():N}.dump");
        try
        {
            var backup = await NativeBackupTools.RunAsync(NativeBackupTools.BuildBackup(profile, PostgresFixture.Password, null, dump!, file, BackupFormat.Custom), TestContext.Current.CancellationToken);
            Assert.True(backup.ExitCode == 0, backup.Log);
            Assert.True(new FileInfo(file).Length > 0);

            var back = await NativeBackupTools.RunAsync(NativeBackupTools.BuildRestore(profile, PostgresFixture.Password, null, restore!, file, BackupFormat.Custom), TestContext.Current.CancellationToken);
            Assert.True(back.ExitCode == 0, back.Log);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
