using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Data;
using Squill.Core.Transactions;
using Squill.Platform.NativeTools;
using Squill.Presentation.Localization;
using Squill.Presentation.Safety;
using Squill.Presentation.Sessions;

namespace Squill.Presentation.Restore;

/// <summary>One way of restoring, as listed by the dialog.</summary>
/// <param name="Method">How the file is restored: <see cref="BackupMethod.GeneratedDump"/> stands for "run as a script".</param>
/// <param name="Label">The localized name.</param>
/// <param name="Available">Whether it can run now.</param>
/// <param name="Notice">Why it cannot run or where the file is read, or <see langword="null"/>.</param>
public sealed record RestoreMethodOption(BackupMethod Method, string Label, bool Available, string? Notice);

/// <summary>
/// The restore dialog: a backup file, the target connection and a method (a SQL file runs through the script runner, a backup goes through the engine's tool or
/// statement). Anything that writes to a production connection asks the production confirmation first.
/// </summary>
public sealed partial class RestoreDialogViewModel : ViewModelBase, IDisposable
{
    private readonly ConnectionSession _session;
    private readonly IDialogService _dialogs;
    private readonly Func<ConnectionProfile, CancellationToken, ValueTask<string?>> _password;
    private readonly Func<string, CancellationToken, Task> _openScript;
    private readonly IUiDispatcher _dispatcher;
    private readonly Func<string, string?> _find;
    private CancellationTokenSource? _cts;

    /// <summary>Creates the dialog.</summary>
    /// <param name="session">The connection that receives the restore.</param>
    /// <param name="dialogs">Used for the file picker and the production confirmation.</param>
    /// <param name="password">Gives the database password of a profile, for the engine tool.</param>
    /// <param name="openScript">Opens a SQL file in a query tab of the session, see <see cref="SqlFileRestore.OpenAsync"/>.</param>
    /// <param name="find">Resolves a tool name to its path; defaults to <see cref="NativeBackupTools.Find(string)"/>.</param>
    /// <param name="dispatcher">Marshals the log lines to the UI thread; defaults to running them in place.</param>
    public RestoreDialogViewModel(
        ConnectionSession session, IDialogService dialogs, Func<ConnectionProfile, CancellationToken, ValueTask<string?>> password,
        Func<string, CancellationToken, Task> openScript, Func<string, string?>? find = null, IUiDispatcher? dispatcher = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(openScript);
        _session = session;
        _dialogs = dialogs;
        _password = password;
        _openScript = openScript;
        _dispatcher = dispatcher ?? new ImmediateDispatcher();
        _find = find ?? NativeBackupTools.Find;
        var methods = new List<RestoreMethodOption> { new(BackupMethod.GeneratedDump, UiText.Get("restore.method.script"), true, null) };
        var dialect = session.Profile.Dialect;
        if (dialect == DatabaseDialect.SqlServer)
            methods.Add(new(BackupMethod.Statement, UiText.Get("restore.method.sqlserver"), true, UiText.Get("backup.serverPath")));
        else if (NativeBackupTools.ToolName(dialect, BackupFormat.Custom, true) is not null)
        {
            // PostgreSQL has two restoring tools: pg_restore for an archive, psql for plain SQL; the file extension tells which one (see FormatOf).
            var tools = string.Join(" / ", new[] { BackupFormat.Custom, BackupFormat.PlainSql }.Select(f => NativeBackupTools.ToolName(dialect, f, true)).Distinct());
            var plan = BackupPlanner.Plan(dialect, BackupFormat.PlainSql, true, _find);
            methods.Add(new(BackupMethod.NativeTool, tools, plan.Method == BackupMethod.NativeTool, plan.Notice));
        }

        Methods = methods;
    }

    /// <summary>Raised when the dialog should close.</summary>
    public event Action<RestoreDialogViewModel>? CloseRequested;

    /// <summary>Gets the dialog title.</summary>
    public string Title { get; } = UiText.Get("restore.title");

    /// <summary>Gets the connection that receives the restore, with its environment.</summary>
    public string Target => _session.Profile.Environment == ConnectionEnvironment.None ? _session.Profile.Name : $"{_session.Profile.Name} ({_session.Profile.Environment})";

    /// <summary>Gets the methods offered; running the file as a script is first.</summary>
    public IReadOnlyList<RestoreMethodOption> Methods { get; }

    /// <summary>Gets or sets the index of the chosen method in <see cref="Methods"/>.</summary>
    [ObservableProperty]
    public partial int MethodIndex { get; set; }

    /// <summary>Gets the chosen method.</summary>
    public RestoreMethodOption Method => Methods[Math.Clamp(MethodIndex, 0, Methods.Count - 1)];

    /// <summary>Gets the notice of the chosen method, or an empty string.</summary>
    public string Notice => Method.Notice ?? "";

    /// <summary>Gets or sets the backup file to read; typed or chosen with <see cref="BrowseCommand"/>.</summary>
    [ObservableProperty]
    public partial string FilePath { get; set; } = "";

    /// <summary>Gets what the run says: empty, running, done or the failure.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>Gets the output of the tool.</summary>
    [ObservableProperty]
    public partial string Log { get; private set; } = "";

    /// <summary>Gets whether a restore is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; private set; }

    partial void OnMethodIndexChanged(int value)
    {
        OnPropertyChanged(nameof(Method));
        OnPropertyChanged(nameof(Notice));
        StartCommand.NotifyCanExecuteChanged();
    }

    private bool CanStart() => !IsRunning && Method.Available;

    private static BackupFormat FormatOf(string path) =>
        Path.GetExtension(path).Equals(".sql", StringComparison.OrdinalIgnoreCase) ? BackupFormat.PlainSql : BackupFormat.Custom;

    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await _dialogs.PickOpenFileAsync(UiText.Get("restore.file"), ["sql", "dump", "backup", "bak"]) is { } path)
            FilePath = path;
    }

    /// <summary>Runs the restore.</summary>
    /// <returns>A task that completes when the restore ended, failed or was cancelled.</returns>
    [RelayCommand(CanExecute = nameof(CanStart))]
    public async Task StartAsync()
    {
        var path = FilePath.Trim();
        var option = Method;
        var onServer = option.Method == BackupMethod.Statement;
        if (path.Length == 0)
        {
            Status = UiText.Get("dump.noFile");
            return;
        }

        if (!onServer && !File.Exists(path))
        {
            Status = UiText.Format("restore.missing", path);
            return;
        }

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsRunning = true;
        Log = "";
        Status = UiText.Get("dump.status.running");
        try
        {
            if (option.Method == BackupMethod.GeneratedDump)
            {
                // The script runner asks the production confirmation itself when the user runs the script.
                await _openScript(path, ct);
                Status = UiText.Get("restore.opened");
                CloseRequested?.Invoke(this);
                return;
            }

            if (!await ConfirmAsync(path))
            {
                Status = UiText.Get("dump.status.cancelled");
                return;
            }

            await RunAsync(option, path, ct);
            Status = UiText.Get("restore.finished");
        }
        catch (OperationCanceledException)
        {
            Status = UiText.Get("dump.status.cancelled");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = UiText.Format("dump.status.failed", ex.Message);
            Append(ex.Message);
        }
        finally
        {
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    // A restore replaces what the database holds, so it is shown to the confirmation as the destructive statement it amounts to.
    private ValueTask<bool> ConfirmAsync(string path)
    {
        var database = _session.Profile.Database ?? _session.Profile.Name;
        var statement = _session.Profile.Dialect == DatabaseDialect.SqlServer
            ? NativeBackupTools.SqlServerRestoreSql(database, path)
            : $"DROP DATABASE {database} /* restore of {Path.GetFileName(path)} */";
        return ProductionRequestBuilder.ConfirmWriteAsync(_dialogs, _session.Profile, ConfirmationKind.SchemaChange, [statement], 1, database, TransactionMode.AutoCommit);
    }

    private async Task RunAsync(RestoreMethodOption option, string path, CancellationToken ct)
    {
        var profile = _session.Profile;
        if (option.Method == BackupMethod.Statement)
        {
            var sql = NativeBackupTools.SqlServerRestoreSql(profile.Database ?? "", path);
            Append(sql);
            using (_session.Transaction.BeginOperation())
            {
                await using var reader = await _session.Connection.ExecuteAsync(sql, [], ct);
                await reader.ReadAllAsync(1, ct);
            }

            return;
        }

        var format = FormatOf(path);
        var plan = BackupPlanner.Plan(profile.Dialect, format, true, _find);
        if (plan.ToolPath is null)
            throw new InvalidOperationException(plan.Notice ?? "");
        var command = NativeBackupTools.BuildRestore(profile, await _password(profile, ct), _session.TunnelPort, plan.ToolPath, path, format);
        var result = await NativeBackupTools.RunAsync(command, ct);
        Append(result.Log);
        if (result.ExitCode != 0)
            throw new InvalidOperationException(UiText.Format("dump.toolExit", Path.GetFileName(plan.ToolPath), result.ExitCode));
    }

    private void Append(string text) => _dispatcher.Post(() => Log += text.EndsWith('\n') ? text : text + "\n");

    /// <summary>Cancels the running restore, or closes the dialog when none runs.</summary>
    [RelayCommand]
    public void Cancel()
    {
        if (_cts is { } cts)
            cts.Cancel();
        else
            CloseRequested?.Invoke(this);
    }

    /// <summary>Cancels a running restore.</summary>
    public void Dispose() => _cts?.Cancel();
}
