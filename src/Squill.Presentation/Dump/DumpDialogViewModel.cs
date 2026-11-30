using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Data;
using Squill.Platform.NativeTools;
using Squill.Presentation.Localization;
using Squill.Presentation.Restore;
using Squill.Presentation.Sessions;

namespace Squill.Presentation.Dump;

/// <summary>What the dump dialog opens on.</summary>
/// <param name="Schema">Only the tables of this schema, or <see langword="null"/> for every schema.</param>
/// <param name="Table">Only this table, or <see langword="null"/>.</param>
/// <param name="DdlOnly">Whether the dialog is "Export DDL": generated SQL, no data.</param>
public sealed record DumpScope(string? Schema, TableInfo? Table, bool DdlOnly);

/// <summary>One way of dumping, as listed by the dialog.</summary>
/// <param name="Method">How the dump is made.</param>
/// <param name="Label">The localized name, with the detected tool version or "not found".</param>
/// <param name="Available">Whether it can run now.</param>
/// <param name="Notice">Why it cannot run or where the file goes, or <see langword="null"/>.</param>
public sealed record DumpMethodOption(BackupMethod Method, string Label, bool Available, string? Notice);

/// <summary>A table the user can tick in the dump dialog.</summary>
public sealed partial class DumpTableItem : ObservableObject
{
    internal DumpTableItem(TableInfo table) => Table = table;

    /// <summary>Gets the table.</summary>
    public TableInfo Table { get; }

    /// <summary>Gets the name shown, qualified by its schema.</summary>
    public string Display => string.IsNullOrEmpty(Table.Schema) ? Table.Name : Table.Schema + "." + Table.Name;

    /// <summary>Gets or sets whether the table is dumped.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;
}

/// <summary>
/// The dump and export DDL dialog: picks the method (generated SQL, the engine's tool or its statement), the tables and the options, then runs the dump
/// with a log and a cancel button.
/// </summary>
public sealed partial class DumpDialogViewModel : ViewModelBase, IDisposable
{
    private readonly ConnectionSession _session;
    private readonly DumpScope _scope;
    private readonly IDialogService _dialogs;
    private readonly Func<ConnectionProfile, CancellationToken, ValueTask<string?>> _password;
    private readonly Func<string, string?> _find;
    private readonly IUiDispatcher _dispatcher;
    private readonly string? _toolPath;
    private CancellationTokenSource? _cts;

    /// <summary>Creates the dialog.</summary>
    /// <param name="session">The connection to dump.</param>
    /// <param name="scope">What the dialog opened on.</param>
    /// <param name="dialogs">Used for the file pickers and the overwrite question.</param>
    /// <param name="password">Gives the database password of a profile, for the engine tool.</param>
    /// <param name="find">Resolves a tool name to its path; defaults to <see cref="NativeBackupTools.Find(string)"/>.</param>
    /// <param name="dispatcher">Marshals the log lines to the UI thread; defaults to running them in place.</param>
    public DumpDialogViewModel(
        ConnectionSession session, DumpScope scope, IDialogService dialogs, Func<ConnectionProfile, CancellationToken, ValueTask<string?>> password,
        Func<string, string?>? find = null, IUiDispatcher? dispatcher = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(password);
        _session = session;
        _scope = scope;
        _dialogs = dialogs;
        _password = password;
        _find = find ?? NativeBackupTools.Find;
        _dispatcher = dispatcher ?? new ImmediateDispatcher();
        var dialect = session.Profile.Dialect;
        var methods = new List<DumpMethodOption> { new(BackupMethod.GeneratedDump, UiText.Get("dump.method.generated"), true, null) };
        if (!scope.DdlOnly)
        {
            switch (dialect)
            {
                case DatabaseDialect.Sqlite:
                    methods.Add(new(BackupMethod.Statement, UiText.Get("dump.method.sqlite"), true, null));
                    break;
                case DatabaseDialect.SqlServer:
                    methods.Add(new(BackupMethod.Statement, UiText.Get("dump.method.sqlserver"), true, UiText.Get("backup.serverPath")));
                    break;
                default:
                    if (NativeBackupTools.ToolName(dialect, BackupFormat.Custom, false) is { } tool)
                    {
                        _toolPath = _find(tool);
                        methods.Add(_toolPath is null
                            ? new(BackupMethod.NativeTool, UiText.Format("dump.method.toolMissing", tool), false, UiText.Format("backup.noTool", tool))
                            : new(BackupMethod.NativeTool, UiText.Format("dump.method.tool", tool, ""), true, null));
                    }

                    break;
            }
        }

        Methods = methods;
        Title = UiText.Get(scope.DdlOnly ? "dump.titleDdl" : "dump.title");
        foreach (var t in session.Schema.Tables.Where(t => t.Kind == TableKind.Table
            && (scope.Schema is null || string.Equals(t.Schema, scope.Schema, StringComparison.OrdinalIgnoreCase))
            && (scope.Table is null || (t.Name == scope.Table.Name && t.Schema == scope.Table.Schema))))
            Tables.Add(new DumpTableItem(t));
        IncludeData = !scope.DdlOnly;
    }

    /// <summary>Raised when the dialog should close.</summary>
    public event Action<DumpDialogViewModel>? CloseRequested;

    /// <summary>Gets the dialog title.</summary>
    public string Title { get; }

    /// <summary>Gets the connection name, shown under the title.</summary>
    public string ConnectionName => _session.Profile.Name;

    /// <summary>Gets whether this is the "Export DDL" flavour: no data, no choice of method.</summary>
    public bool DdlOnly => _scope.DdlOnly;

    /// <summary>Gets the methods offered; the generated dump is first.</summary>
    public IReadOnlyList<DumpMethodOption> Methods { get; private set; }

    /// <summary>Gets or sets the index of the chosen method in <see cref="Methods"/>.</summary>
    [ObservableProperty]
    public partial int MethodIndex { get; set; }

    /// <summary>Gets the chosen method.</summary>
    public DumpMethodOption Method => Methods[Math.Clamp(MethodIndex, 0, Methods.Count - 1)];

    /// <summary>Gets whether the tables and the options apply: only the generated dump chooses them.</summary>
    public bool ShowsGeneratedOptions => Method.Method == BackupMethod.GeneratedDump;

    /// <summary>Gets whether the PostgreSQL archive format can be chosen.</summary>
    public bool ShowsFormat => Method.Method == BackupMethod.NativeTool && _session.Profile.Dialect == DatabaseDialect.PostgreSql;

    /// <summary>Gets the notice of the chosen method, or an empty string.</summary>
    public string Notice => Method.Notice ?? "";

    /// <summary>Gets the tables that can be ticked.</summary>
    public ObservableCollection<DumpTableItem> Tables { get; } = [];

    /// <summary>Gets or sets whether the rows are written as <c>INSERT</c> statements.</summary>
    [ObservableProperty]
    public partial bool IncludeData { get; set; }

    /// <summary>Gets or sets whether the views are written.</summary>
    [ObservableProperty]
    public partial bool IncludeViews { get; set; } = true;

    /// <summary>Gets or sets whether the functions and procedures are written.</summary>
    [ObservableProperty]
    public partial bool IncludeRoutines { get; set; } = true;

    /// <summary>Gets or sets whether <c>DROP ... IF EXISTS</c> statements come first.</summary>
    [ObservableProperty]
    public partial bool DropIfExists { get; set; }

    /// <summary>Gets or sets whether <c>pg_dump</c> writes its custom archive format instead of plain SQL.</summary>
    [ObservableProperty]
    public partial bool CustomFormat { get; set; } = true;

    /// <summary>Gets or sets the destination file; typed or chosen with <see cref="BrowseCommand"/>.</summary>
    [ObservableProperty]
    public partial string FilePath { get; set; } = "";

    /// <summary>Gets or sets what the run says: empty, running, done or the failure.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>Gets the log of the run: the table being written, or the output of the tool.</summary>
    [ObservableProperty]
    public partial string Log { get; private set; } = "";

    /// <summary>Gets whether a dump is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsRunning { get; private set; }

    partial void OnMethodIndexChanged(int value)
    {
        OnPropertyChanged(nameof(Method));
        OnPropertyChanged(nameof(ShowsGeneratedOptions));
        OnPropertyChanged(nameof(ShowsFormat));
        OnPropertyChanged(nameof(Notice));
        StartCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Reads the version of the engine tool and puts it in the label of its method.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>A task that completes when the label is updated.</returns>
    public async Task LoadAsync(CancellationToken ct)
    {
        if (_toolPath is null || Methods.FirstOrDefault(m => m.Method == BackupMethod.NativeTool) is not { } option)
            return;
        var tool = NativeBackupTools.ToolName(_session.Profile.Dialect, BackupFormat.Custom, false)!;
        var major = await NativeBackupTools.ReadMajorVersionAsync(_toolPath, ct);
        var notice = _session.Profile.Dialect == DatabaseDialect.PostgreSql && major is { } m
            && int.TryParse(_session.Connection.ServerVersion.Split('.')[0], out var server) ? BackupPlanner.VersionWarning(m, server) : null;
        var updated = option with { Label = UiText.Format("dump.method.tool", tool, major?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""), Notice = notice };
        var index = Methods.ToList().IndexOf(option);
        Methods = [.. Methods.Select(x => x == option ? updated : x)];
        OnPropertyChanged(nameof(Methods));
        if (MethodIndex == index)
            OnMethodIndexChanged(index);
    }

    /// <summary>Gets the file extension suggested to the save dialog, without the dot.</summary>
    public string SuggestedExtension => Method.Method switch
    {
        BackupMethod.GeneratedDump => "sql",
        BackupMethod.Statement => _session.Profile.Dialect == DatabaseDialect.Sqlite ? "db" : "bak",
        _ => ShowsFormat && CustomFormat ? "dump" : "sql",
    };

    private bool CanStart() => !IsRunning && Method.Available;

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var name = _scope.Table?.Name ?? _scope.Schema ?? _session.Profile.Database ?? _session.Profile.Name;
        if (await _dialogs.PickSaveFileAsync(name, SuggestedExtension) is { } path)
            FilePath = path;
    }

    /// <summary>Runs the dump.</summary>
    /// <returns>A task that completes when the dump ended, failed or was cancelled.</returns>
    [RelayCommand(CanExecute = nameof(CanStart))]
    public async Task StartAsync()
    {
        var path = FilePath.Trim();
        if (path.Length == 0)
        {
            Status = UiText.Get("dump.noFile");
            return;
        }

        var option = Method;
        var onServer = option.Method == BackupMethod.Statement && _session.Profile.Dialect == DatabaseDialect.SqlServer;
        if (!onServer && File.Exists(path) && !await _dialogs.ConfirmAsync(UiText.Get("dump.overwrite.title"), UiText.Format("dump.overwrite", path)))
            return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        IsRunning = true;
        Log = "";
        Status = UiText.Get("dump.status.running");
        try
        {
            await RunAsync(option, path, ct);
            Status = UiText.Format("dump.status.done", path);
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

    private async Task RunAsync(DumpMethodOption option, string path, CancellationToken ct)
    {
        var profile = _session.Profile;
        switch (option.Method)
        {
            case BackupMethod.GeneratedDump:
                var selected = Tables.Where(t => t.IsSelected).Select(t => t.Table).ToList();
                var options = new DumpOptions
                {
                    Tables = selected,
                    IncludeData = IncludeData,
                    IncludeViews = IncludeViews,
                    IncludeRoutines = IncludeRoutines,
                    DropIfExists = DropIfExists,
                };
                await SchemaDumpWriter.WriteAsync(path, _session.Connection, profile.Dialect, _session.Schema, options, new LogSink(this), ct);
                break;
            case BackupMethod.Statement:
                var sql = profile.Dialect == DatabaseDialect.Sqlite
                    ? NativeBackupTools.SqliteBackupSql(path)
                    : NativeBackupTools.SqlServerBackupSql(profile.Database ?? "", path);
                if (profile.Dialect == DatabaseDialect.Sqlite && File.Exists(path))
                    File.Delete(path); // VACUUM INTO refuses an existing file; the user confirmed the replacement above
                Append(sql);
                using (_session.Transaction.BeginOperation())
                {
                    await using var reader = await _session.Connection.ExecuteAsync(sql, [], ct);
                    await reader.ReadAllAsync(1, ct);
                }

                break;
            default:
                var format = ShowsFormat && !CustomFormat ? BackupFormat.PlainSql : BackupFormat.Custom;
                var command = NativeBackupTools.BuildBackup(profile, await _password(profile, ct), _session.TunnelPort, _toolPath!, path, format);
                var result = await NativeBackupTools.RunAsync(command, ct);
                Append(result.Log);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(UiText.Format("dump.toolExit", Path.GetFileName(_toolPath!), result.ExitCode));
                break;
        }
    }

    private void Append(string text) => _dispatcher.Post(() => Log += text.EndsWith('\n') ? text : text + "\n");

    /// <summary>Cancels the running dump, or closes the dialog when none runs.</summary>
    [RelayCommand]
    public void Cancel()
    {
        if (_cts is { } cts)
            cts.Cancel();
        else
            CloseRequested?.Invoke(this);
    }

    /// <summary>Cancels a running dump.</summary>
    public void Dispose() => _cts?.Cancel();

    private sealed class LogSink(DumpDialogViewModel owner) : IProgress<string>
    {
        public void Report(string value) => owner.Append(UiText.Format("dump.writing", value));
    }
}
