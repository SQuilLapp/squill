using Squill.Core;
using Squill.Platform.NativeTools;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Restore;

/// <summary>How a backup or restore is done.</summary>
public enum BackupMethod
{
    /// <summary>The engine's own client tool runs as a child process.</summary>
    NativeTool,

    /// <summary>A statement runs on the connection (<c>VACUUM INTO</c> for SQLite, <c>BACKUP DATABASE</c> for SQL Server).</summary>
    Statement,

    /// <summary>No tool is available: the generated SQL dump is offered instead.</summary>
    GeneratedDump,
}

/// <summary>The decision of <see cref="BackupPlanner.Plan"/>.</summary>
/// <param name="Method">How to proceed.</param>
/// <param name="ToolPath">The tool to run when <paramref name="Method"/> is <see cref="BackupMethod.NativeTool"/>.</param>
/// <param name="Notice">What the dialog tells the user, or <see langword="null"/>: why the dump replaces the tool, or that the file is on the server.</param>
public sealed record BackupPlan(BackupMethod Method, string? ToolPath, string? Notice);

/// <summary>Chooses between the engine tool, a statement and the generated dump.</summary>
public static class BackupPlanner
{
    /// <summary>Plans a backup or a restore for a dialect.</summary>
    /// <param name="dialect">The engine.</param>
    /// <param name="format">The PostgreSQL format.</param>
    /// <param name="restore">Whether this is a restore.</param>
    /// <param name="find">Resolves an executable name to its full path, or <see langword="null"/> when missing.</param>
    /// <returns>The plan.</returns>
    public static BackupPlan Plan(DatabaseDialect dialect, BackupFormat format, bool restore, Func<string, string?> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        switch (dialect)
        {
            case DatabaseDialect.Sqlite:
                return new BackupPlan(BackupMethod.Statement, null, null);
            case DatabaseDialect.SqlServer:
                return new BackupPlan(BackupMethod.Statement, null, UiText.Get("backup.serverPath"));
        }
        if (NativeBackupTools.ToolName(dialect, format, restore) is { } tool)
        {
            if (find(tool) is { } path)
                return new BackupPlan(BackupMethod.NativeTool, path, null);
            return new BackupPlan(BackupMethod.GeneratedDump, null, UiText.Format("backup.noTool", tool));
        }
        return new BackupPlan(BackupMethod.GeneratedDump, null, UiText.Format("backup.noTool", dialect));
    }

    /// <summary>Warns when <c>pg_dump</c> is older than the server, which it then refuses to dump.</summary>
    /// <param name="toolMajor">The tool's major version.</param>
    /// <param name="serverMajor">The server's major version.</param>
    /// <returns>The warning, or <see langword="null"/> when the versions fit.</returns>
    public static string? VersionWarning(int toolMajor, int serverMajor) =>
        NativeBackupTools.IsPostgresToolTooOld(toolMajor, serverMajor) ? UiText.Format("backup.versionTooOld", toolMajor, serverMajor) : null;
}
