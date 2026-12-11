using Squill.Core;
using Squill.Platform.NativeTools;
using Squill.Presentation.Restore;
using Xunit;

namespace Squill.Presentation.Tests.Restore;

public sealed class BackupPlannerTests
{
    [Theory]
    [InlineData(DatabaseDialect.PostgreSql, BackupFormat.Custom, false, "pg_dump")]
    [InlineData(DatabaseDialect.PostgreSql, BackupFormat.Custom, true, "pg_restore")]
    [InlineData(DatabaseDialect.PostgreSql, BackupFormat.PlainSql, true, "psql")]
    [InlineData(DatabaseDialect.MySql, BackupFormat.PlainSql, false, "mysqldump")]
    [InlineData(DatabaseDialect.MySql, BackupFormat.PlainSql, true, "mysql")]
    public void Plan_WithTheToolFound_RunsIt(DatabaseDialect dialect, BackupFormat format, bool restore, string tool)
    {
        var plan = BackupPlanner.Plan(dialect, format, restore, name => "/bin/" + name);

        Assert.Equal(BackupMethod.NativeTool, plan.Method);
        Assert.Equal("/bin/" + tool, plan.ToolPath);
        Assert.Null(plan.Notice);
    }

    [Theory]
    [InlineData(DatabaseDialect.PostgreSql)]
    [InlineData(DatabaseDialect.MySql)]
    [InlineData(DatabaseDialect.Oracle)]
    public void Plan_WithoutTheTool_OffersTheGeneratedDumpAndSaysWhy(DatabaseDialect dialect)
    {
        var plan = BackupPlanner.Plan(dialect, BackupFormat.Custom, false, _ => null);

        Assert.Equal(BackupMethod.GeneratedDump, plan.Method);
        Assert.False(string.IsNullOrEmpty(plan.Notice));
    }

    [Fact]
    public void Plan_SqliteNeedsNoTool_AndSqlServerSaysTheFileIsOnTheServer()
    {
        var sqlite = BackupPlanner.Plan(DatabaseDialect.Sqlite, BackupFormat.Custom, false, _ => null);
        var sqlServer = BackupPlanner.Plan(DatabaseDialect.SqlServer, BackupFormat.Custom, false, _ => null);

        Assert.Equal(BackupMethod.Statement, sqlite.Method);
        Assert.Null(sqlite.Notice);
        Assert.Equal(BackupMethod.Statement, sqlServer.Method);
        Assert.False(string.IsNullOrEmpty(sqlServer.Notice));
    }

    [Fact]
    public void VersionWarning_OnlyWhenTheToolIsOlderThanTheServer()
    {
        Assert.NotNull(BackupPlanner.VersionWarning(15, 17));
        Assert.Null(BackupPlanner.VersionWarning(17, 17));
        Assert.Null(BackupPlanner.VersionWarning(18, 17));
    }
}
