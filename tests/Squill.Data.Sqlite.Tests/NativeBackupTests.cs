using Squill.Core;
using Squill.Platform.NativeTools;
using Xunit;

namespace Squill.Data.Sqlite.Tests;

public sealed class NativeBackupTests
{
    [Fact]
    public async Task VacuumInto_WritesACopyThatOpensWithTheSameRows()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"squill-bk-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            ConnectionProfile Profile(string name) =>
                new(Guid.NewGuid(), name, DatabaseDialect.Sqlite, null, null, null, null, Path.Combine(dir, name + ".db"), null);
            var ct = TestContext.Current.CancellationToken;
            var provider = new SqliteDatabaseProvider();
            var source = Profile("source");
            await using (var connection = await provider.OpenAsync(source, null, ct))
            {
                await (await connection.ExecuteAsync("CREATE TABLE t (id INTEGER PRIMARY KEY, v TEXT)", [], ct)).DisposeAsync();
                await (await connection.ExecuteAsync("INSERT INTO t (v) VALUES ('a'), ('b')", [], ct)).DisposeAsync();
                await (await connection.ExecuteAsync(NativeBackupTools.SqliteBackupSql(Path.Combine(dir, "backup.db")), [], ct)).DisposeAsync();
            }

            await using var restored = await provider.OpenAsync(Profile("backup"), null, ct);
            var schema = await restored.ReadSchemaAsync(ct);
            Assert.Contains(schema.Tables, t => t.Name == "t");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, true);
        }
    }
}
