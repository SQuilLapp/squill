using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Squill.Core;

namespace Squill.Platform.NativeTools;

/// <summary>The file format of a PostgreSQL backup.</summary>
public enum BackupFormat
{
    /// <summary>The custom archive format of <c>pg_dump -Fc</c>, restored with <c>pg_restore</c>.</summary>
    Custom,

    /// <summary>Plain SQL text.</summary>
    PlainSql,
}

/// <summary>A child process to start: no shell, the password only in <see cref="Environment"/>.</summary>
/// <param name="FileName">Full path of the executable.</param>
/// <param name="Arguments">The arguments, passed one by one without any shell quoting.</param>
/// <param name="Environment">Extra environment variables, such as <c>PGPASSWORD</c>.</param>
/// <param name="StdinFile">A file piped to the standard input, or <see langword="null"/>.</param>
public sealed record NativeToolCommand(string FileName, IReadOnlyList<string> Arguments, IReadOnlyDictionary<string, string> Environment, string? StdinFile = null);

/// <summary>The outcome of a finished <see cref="NativeToolCommand"/>.</summary>
/// <param name="ExitCode">The process exit code; 0 means success.</param>
/// <param name="Log">Standard output and standard error in arrival order, shown to the user at the end.</param>
public sealed record NativeToolResult(int ExitCode, string Log);

/// <summary>
/// Finds the backup tools of the database engines (<c>pg_dump</c>, <c>pg_restore</c>, <c>mysqldump</c>, <c>mysql</c>), builds their command lines and runs them.
/// SQLite and SQL Server need no tool: <see cref="SqliteBackupSql"/> and <see cref="SqlServerBackupSql"/> give the statement to run on the connection.
/// </summary>
public static partial class NativeBackupTools
{
    /// <summary>Looks a tool up on <c>PATH</c>, then in the default Windows install folders.</summary>
    /// <param name="name">Executable name without extension.</param>
    /// <returns>The full path, or <see langword="null"/> when not found.</returns>
    public static string? Find(string name) =>
        Find(name, Environment.GetEnvironmentVariable("PATH"), OperatingSystem.IsWindows(), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

    /// <summary>Looks a tool up in explicit directories.</summary>
    /// <param name="name">Executable name without extension.</param>
    /// <param name="path">Value of the <c>PATH</c> variable.</param>
    /// <param name="windows">Whether to use <c>PATHEXT</c> and search the default install folders.</param>
    /// <param name="programFiles">The <c>Program Files</c> folder holding the default installs.</param>
    /// <returns>The full path, or <see langword="null"/> when not found.</returns>
    public static string? Find(string name, string? path, bool windows, string programFiles)
    {
        ArgumentNullException.ThrowIfNull(name);
        var extensions = windows ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE").Split(';', StringSplitOptions.RemoveEmptyEntries) : [""];
        IEnumerable<string> directories = (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        if (windows)
            directories = directories.Concat(InstallFolders(programFiles));
        return (from directory in directories from extension in extensions select Path.Combine(directory, name + extension)).FirstOrDefault(File.Exists);
    }

    /// <summary>Gets the tool that backs up or restores a dialect.</summary>
    /// <param name="dialect">The engine.</param>
    /// <param name="format">The PostgreSQL format; <see cref="BackupFormat.Custom"/> restores with <c>pg_restore</c>.</param>
    /// <param name="restore">Whether the restoring tool is wanted.</param>
    /// <returns>The executable name, or <see langword="null"/> when the engine uses a statement instead of a tool.</returns>
    public static string? ToolName(DatabaseDialect dialect, BackupFormat format, bool restore) => dialect switch
    {
        DatabaseDialect.PostgreSql when !restore => "pg_dump",
        DatabaseDialect.PostgreSql => format == BackupFormat.Custom ? "pg_restore" : "psql",
        DatabaseDialect.MySql => restore ? "mysql" : "mysqldump",
        _ => null,
    };

    /// <summary>Builds the backup command of an engine that has a tool.</summary>
    /// <param name="profile">The connection to back up.</param>
    /// <param name="password">The database password; passed through the environment only.</param>
    /// <param name="tunnelPort">Local port of the open SSH tunnel; the tool then connects to <c>127.0.0.1</c> on that port.</param>
    /// <param name="toolPath">Full path of the tool found by <see cref="Find(string)"/>.</param>
    /// <param name="outputFile">The backup file to write.</param>
    /// <param name="format">The PostgreSQL format; MySQL always writes plain SQL.</param>
    /// <returns>The command.</returns>
    /// <exception cref="NotSupportedException">The engine has no backup tool.</exception>
    public static NativeToolCommand BuildBackup(ConnectionProfile profile, string? password, int? tunnelPort, string toolPath, string outputFile, BackupFormat format)
    {
        profile = Tunnel(profile, tunnelPort);
        return profile.Dialect switch
        {
            DatabaseDialect.PostgreSql => new(toolPath,
                [.. PgConnection(profile), "--no-password", format == BackupFormat.Custom ? "-Fc" : "-Fp", "-f", outputFile, "-d", profile.Database ?? ""],
                PgEnvironment(profile, password)),
            DatabaseDialect.MySql => new(toolPath,
                [.. MySqlConnection(profile), "--single-transaction", "--routines", "--triggers", "--result-file=" + outputFile, profile.Database ?? ""],
                MySqlEnvironment(password)),
            _ => throw new NotSupportedException($"{profile.Dialect} has no backup tool."),
        };
    }

    /// <summary>Builds the restore command: <c>pg_restore</c> for a custom archive, <c>psql</c> for plain PostgreSQL SQL, <c>mysql</c> for MySQL.</summary>
    /// <param name="profile">The connection to restore into.</param>
    /// <param name="password">The database password; passed through the environment only.</param>
    /// <param name="tunnelPort">Local port of the open SSH tunnel.</param>
    /// <param name="toolPath">Full path of the tool.</param>
    /// <param name="inputFile">The backup file to read.</param>
    /// <param name="format">The PostgreSQL format.</param>
    /// <returns>The command.</returns>
    /// <exception cref="NotSupportedException">The engine has no restore tool.</exception>
    public static NativeToolCommand BuildRestore(ConnectionProfile profile, string? password, int? tunnelPort, string toolPath, string inputFile, BackupFormat format)
    {
        profile = Tunnel(profile, tunnelPort);
        return profile.Dialect switch
        {
            DatabaseDialect.PostgreSql when format == BackupFormat.Custom => new(toolPath,
                [.. PgConnection(profile), "--no-password", "--clean", "--if-exists", "-d", profile.Database ?? "", inputFile],
                PgEnvironment(profile, password)),
            DatabaseDialect.PostgreSql => new(toolPath,
                [.. PgConnection(profile), "--no-password", "-v", "ON_ERROR_STOP=1", "-d", profile.Database ?? "", "-f", inputFile],
                PgEnvironment(profile, password)),
            DatabaseDialect.MySql => new(toolPath, [.. MySqlConnection(profile), profile.Database ?? ""], MySqlEnvironment(password), inputFile),
            _ => throw new NotSupportedException($"{profile.Dialect} has no restore tool."),
        };
    }

    /// <summary>Gets the SQLite backup statement; it needs no tool and the destination must not exist.</summary>
    /// <param name="file">The backup file to create.</param>
    /// <returns>A <c>VACUUM INTO</c> statement.</returns>
    public static string SqliteBackupSql(string file) => "VACUUM INTO " + Literal(file);

    /// <summary>Gets the SQL Server backup statement.</summary>
    /// <param name="database">The database name.</param>
    /// <param name="serverPath">The backup file path <b>on the server</b>, not on this machine.</param>
    /// <returns>A <c>BACKUP DATABASE</c> statement.</returns>
    public static string SqlServerBackupSql(string database, string serverPath) =>
        $"BACKUP DATABASE {Bracket(database)} TO DISK = N{Literal(serverPath)} WITH INIT";

    /// <summary>Gets the SQL Server restore statement.</summary>
    /// <param name="database">The database name.</param>
    /// <param name="serverPath">The backup file path <b>on the server</b>.</param>
    /// <returns>A <c>RESTORE DATABASE</c> statement that replaces the database.</returns>
    public static string SqlServerRestoreSql(string database, string serverPath) =>
        $"RESTORE DATABASE {Bracket(database)} FROM DISK = N{Literal(serverPath)} WITH REPLACE";

    /// <summary>Reads the major version out of a tool's <c>--version</c> output, such as <c>pg_dump (PostgreSQL) 16.2</c>.</summary>
    /// <param name="output">The text printed by the tool.</param>
    /// <returns>The major version, or <see langword="null"/> when none is found.</returns>
    public static int? ParseMajorVersion(string output)
    {
        var match = VersionPattern().Match(output ?? "");
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Tells whether <c>pg_dump</c> would refuse the server: its major version must not be older than the server's.</summary>
    /// <param name="toolMajor">The tool's major version.</param>
    /// <param name="serverMajor">The server's major version.</param>
    /// <returns><see langword="true"/> when the tool is older than the server.</returns>
    public static bool IsPostgresToolTooOld(int toolMajor, int serverMajor) => toolMajor < serverMajor;

    /// <summary>Runs <c>&lt;tool&gt; --version</c>.</summary>
    /// <param name="toolPath">Full path of the tool.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>The major version, or <see langword="null"/> when it cannot be read.</returns>
    public static async Task<int?> ReadMajorVersionAsync(string toolPath, CancellationToken ct)
    {
        var result = await RunAsync(new NativeToolCommand(toolPath, ["--version"], new Dictionary<string, string>()), ct);
        return result.ExitCode == 0 ? ParseMajorVersion(result.Log) : null;
    }

    /// <summary>Runs a command as a child process without a shell; cancelling kills the whole process tree.</summary>
    /// <param name="command">What to run.</param>
    /// <param name="ct">Cancels the run.</param>
    /// <returns>The exit code and the captured output.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled; the process is gone.</exception>
    public static async Task<NativeToolResult> RunAsync(NativeToolCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var info = new ProcessStartInfo(command.FileName)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in command.Arguments)
            info.ArgumentList.Add(argument);
        foreach (var (name, value) in command.Environment)
            info.Environment[name] = value;

        var log = new StringBuilder();
        void Append(string? line)
        {
            if (line is null)
                return;
            lock (log)
                log.AppendLine(line);
        }

        using var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) => Append(e.Data);
        process.ErrorDataReceived += (_, e) => Append(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            if (command.StdinFile is { } stdin)
            {
                try
                {
                    await using var file = File.OpenRead(stdin);
                    await file.CopyToAsync(process.StandardInput.BaseStream, ct);
                }
                catch (IOException)
                {
                    // The tool closed its input early (it failed); its exit code and log explain why.
                }
            }
            process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
        lock (log)
            return new NativeToolResult(process.ExitCode, log.ToString());
    }

    private static ConnectionProfile Tunnel(ConnectionProfile profile, int? tunnelPort) =>
        tunnelPort is { } port ? profile with { Host = "127.0.0.1", Port = port } : profile;

    private static List<string> PgConnection(ConnectionProfile profile) => Options(("-h", profile.Host), ("-p", Port(profile)), ("-U", profile.UserName));

    private static List<string> MySqlConnection(ConnectionProfile profile)
    {
        var args = Options(("-h", profile.Host), ("-P", Port(profile)), ("-u", profile.UserName));
        // MariaDB clients use other option names, so the option is only sent to MySQL.
        if (!profile.MariaDb && profile.Tls switch { TlsMode.Disable => "DISABLED", TlsMode.Require => "REQUIRED", TlsMode.VerifyFull => "VERIFY_IDENTITY", _ => null } is { } mode)
            args.Add("--ssl-mode=" + mode);
        return args;
    }

    private static Dictionary<string, string> PgEnvironment(ConnectionProfile profile, string? password)
    {
        var environment = new Dictionary<string, string>();
        if (!string.IsNullOrEmpty(password))
            environment["PGPASSWORD"] = password;
        if (profile.Tls switch { TlsMode.Disable => "disable", TlsMode.Require => "require", TlsMode.VerifyFull => "verify-full", _ => null } is { } mode)
            environment["PGSSLMODE"] = mode;
        return environment;
    }

    private static Dictionary<string, string> MySqlEnvironment(string? password) =>
        string.IsNullOrEmpty(password) ? [] : new() { ["MYSQL_PWD"] = password };

    // Drops an option together with its flag when the profile leaves the value empty.
    private static List<string> Options(params (string Flag, string? Value)[] pairs) =>
        [.. pairs.Where(p => !string.IsNullOrEmpty(p.Value)).SelectMany(p => new[] { p.Flag, p.Value! })];

    private static string? Port(ConnectionProfile profile) => profile.Port?.ToString(CultureInfo.InvariantCulture);

    private static string Literal(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string Bracket(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    // shortcut: the three documented install roots under Program Files only; upgrade when a client ships elsewhere.
    private static IEnumerable<string> InstallFolders(string programFiles)
    {
        foreach (var product in new[] { "PostgreSQL", "MySQL", "MariaDB" })
        {
            var root = Path.Combine(programFiles, product);
            if (!Directory.Exists(root))
                continue;
            foreach (var version in Directory.EnumerateDirectories(root).OrderDescending(StringComparer.Ordinal))
                yield return Path.Combine(version, "bin");
        }
    }

    [GeneratedRegex(@"(\d+)(?:\.\d+)*")]
    private static partial Regex VersionPattern();
}
