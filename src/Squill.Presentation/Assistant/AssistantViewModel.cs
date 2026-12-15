using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Squill.Core;
using Squill.Platform.Assistant;
using Squill.Platform.Secrets;
using Squill.Platform.Settings;
using Squill.Presentation.Compare;
using Squill.Presentation.Editor;
using Squill.Presentation.Localization;
using Squill.Presentation.Results;
using Squill.Sql.Analysis;
using Squill.Sql.Syntax;

namespace Squill.Presentation.Assistant;

/// <summary>What the assistant is asked to do.</summary>
public enum AssistantAction
{
    /// <summary>Write SQL from the prompt.</summary>
    Generate,

    /// <summary>Explain the selected statement.</summary>
    Explain,

    /// <summary>Correct the statement that failed.</summary>
    Fix,
}

/// <summary>A statement that failed in the query tab.</summary>
/// <param name="Sql">The statement text as it was run.</param>
/// <param name="Error">The engine error message.</param>
public sealed record AssistantFailure(string Sql, string Error);

/// <summary>One part of a reply: prose or a fenced SQL block.</summary>
/// <param name="Text">The block text without the fences.</param>
/// <param name="IsSql">Whether the block was a fenced code block.</param>
public sealed record AssistantBlock(string Text, bool IsSql);

/// <summary>Per query tab: asks the assistant to generate, explain or fix SQL and offers the answer as a proposal. It never runs SQL; the user runs inserted text through the normal run path.</summary>
public sealed partial class AssistantViewModel : ViewModelBase
{
    private const int MaxHistoryMessages = 12;

    private readonly ISqlEditor _editor;
    private readonly ConnectionProfile _profile;
    private readonly Func<SchemaSnapshot> _schema;
    private readonly ISettingsStore _settings;
    private readonly ISecretStore _secrets;
    private readonly Func<AssistantSettings, IAssistantProvider> _providers;
    private readonly Func<AssistantFailure?> _failure;
    private readonly Action<string>? _copy;
    private readonly Func<IGridDataSource?>? _currentResult;
    private readonly List<AssistantMessage> _history = [];
    private readonly AssistantPanelState? _panel;
    private CancellationTokenSource? _cts;
    private AssistantFailure? _fixing;
    private bool _isOpen;
    private string _pendingUserText = "";
    private int _tokensIn;
    private int _tokensOut;

    /// <summary>Creates the assistant of a query tab.</summary>
    /// <param name="editor">The editor holding the script.</param>
    /// <param name="profile">The connection profile; its environment and dialect drive the context.</param>
    /// <param name="schema">Gives the current schema snapshot of the session.</param>
    /// <param name="settings">Provides <see cref="AppSettings.Assistant"/>.</param>
    /// <param name="secrets">Holds the API key, only checked for presence here.</param>
    /// <param name="providers">Creates the provider for the settings in force.</param>
    /// <param name="failure">Gives the statement that failed last in the tab, or <see langword="null"/>.</param>
    /// <param name="copy">Puts text on the clipboard; <see langword="null"/> when the head has none.</param>
    /// <param name="currentResult">Gives the grid of the result shown in the tab, or <see langword="null"/>; read only when the user ticks sample rows and the setting allows it.</param>
    /// <param name="panel">The panel state shared by the tabs of the workspace, or <see langword="null"/> to keep the open state in this view-model.</param>
    public AssistantViewModel(
        ISqlEditor editor,
        ConnectionProfile profile,
        Func<SchemaSnapshot> schema,
        ISettingsStore settings,
        ISecretStore secrets,
        Func<AssistantSettings, IAssistantProvider> providers,
        Func<AssistantFailure?> failure,
        Action<string>? copy = null,
        Func<IGridDataSource?>? currentResult = null,
        AssistantPanelState? panel = null)
    {
        _editor = editor;
        _profile = profile;
        _schema = schema;
        _settings = settings;
        _secrets = secrets;
        _providers = providers;
        _failure = failure;
        _copy = copy;
        _currentResult = currentResult;
        _panel = panel;
        if (_panel is not null)
            _panel.PropertyChanged += OnPanelChanged;
    }

    private void OnPanelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AssistantPanelState.IsOpen))
            OnPropertyChanged(nameof(IsOpen));
    }

    /// <summary>Gets the panel state shared by the tabs (open and width), or <see langword="null"/> when none was given.</summary>
    public AssistantPanelState? Panel => _panel;

    /// <summary>Gets or sets the action the next request performs.</summary>
    [ObservableProperty]
    public partial AssistantAction Action { get; set; }

    /// <summary>Gets or sets the text the user typed for <see cref="AssistantAction.Generate"/>.</summary>
    [ObservableProperty]
    public partial string Prompt { get; set; } = "";

    /// <summary>Gets or sets whether the panel is shown; shared by all tabs when a <see cref="AssistantPanelState"/> was given.</summary>
    public bool IsOpen
    {
        get => _panel?.IsOpen ?? _isOpen;
        set
        {
            if (_panel is not null)
                _panel.IsOpen = value;
            else
                SetProperty(ref _isOpen, value);
        }
    }

    /// <summary>Gets whether the assistant is on and has what it needs (key or local server); the heads show the quick actions only then.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFix))]
    public partial bool IsReady { get; private set; }

    /// <summary>Gets the localized provider and the model, empty while not ready.</summary>
    [ObservableProperty]
    public partial string ProviderText { get; private set; } = "";

    /// <summary>Gets the chip naming the connection whose schema is sent.</summary>
    public string ContextChipText => UiText.Format("assistant.chip.schema", _profile.Name);

    /// <summary>Gets whether the connection is Production, so the chip uses the Production colours and wording.</summary>
    public bool IsProduction => Redact();

    /// <summary>Gets whether "Fix error" can be offered: the assistant is ready and a statement failed in the tab.</summary>
    public bool CanFix => IsReady && _failure() is not null;

    /// <summary>Tells the view-model that the tab's last failure was set or cleared, so <see cref="CanFix"/> follows.</summary>
    public void NotifyFailureChanged() => OnPropertyChanged(nameof(CanFix));

    /// <summary>Gets the visible conversation; what is sent stays capped at the last 12 messages.</summary>
    public ObservableCollection<AssistantEntry> Entries { get; } = [];

    /// <summary>Gets the token line of the last reply and the conversation, empty before the first reply.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    /// <summary>Gets the first SQL block of the latest reply to a <see cref="AssistantAction.Fix"/> request, otherwise <see langword="null"/>.</summary>
    [ObservableProperty]
    public partial AssistantBlock? FixProposal { get; private set; }

    /// <summary>Gets whether the assistant is turned on in the settings; the heads hide their entry points while it is not.</summary>
    [ObservableProperty]
    public partial bool IsFeatureEnabled { get; private set; }

    /// <summary>Gets the reason the assistant cannot be used, empty when it can; the panel links to the settings next to it.</summary>
    [ObservableProperty]
    public partial string DisabledReason { get; private set; } = "";

    /// <summary>Gets or sets whether the next request carries the first rows of the current result; reset after each send. Rows go out only when <see cref="CanIncludeSampleRows"/> and the connection is not Production.</summary>
    [ObservableProperty]
    public partial bool IncludeSampleRows { get; set; }

    /// <summary>Gets whether the setting allows sample rows and the current result has a column and a row.</summary>
    [ObservableProperty]
    public partial bool CanIncludeSampleRows { get; private set; }

    partial void OnIncludeSampleRowsChanged(bool value)
    {
        // The preview is what is sent: rebuild it so it always matches the switch.
        if (Preview is not null)
            _ = PrepareAsync(CancellationToken.None);
    }

    /// <summary>Gets the exact request waiting for <see cref="SendAsync"/> or <see cref="CancelPreview"/>, or <see langword="null"/>.</summary>
    [ObservableProperty]
    public partial AssistantPayloadPreview? Preview { get; private set; }

    /// <summary>Gets whether a request is in flight.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets the last failure message, empty when none.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>Gets the blocks of the last reply.</summary>
    public ObservableCollection<AssistantBlock> Blocks { get; } = [];

    /// <summary>Gets the rows comparing the failed statement with the first SQL block of a <see cref="AssistantAction.Fix"/> reply; empty otherwise.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AlignedLine> Diff { get; private set; } = [];

    /// <summary>Gets the number of earlier messages sent along with the next request.</summary>
    public int HistoryCount => _history.Count;

    /// <summary>Opens the panel for an action; the palette actions call this.</summary>
    /// <param name="action">What to do.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes once the availability is known and, for explain and fix, the preview is built.</returns>
    public async Task BeginAsync(AssistantAction action, CancellationToken ct = default)
    {
        Action = action;
        IsOpen = true;
        await RefreshAsync(ct);
        if (action != AssistantAction.Generate && DisabledReason.Length == 0)
            await PrepareAsync(ct);
    }

    /// <summary>Checks the settings and the key and updates <see cref="DisabledReason"/>.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the reason is set.</returns>
    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var s = (await _settings.LoadAsync(ct)).Assistant ?? AssistantSettings.Default;
        IsFeatureEnabled = s.Enabled;
        var provider = s.IsCli
            ? Path.GetFileNameWithoutExtension(s.CliCommand)
            : UiText.Get(s.Provider == AssistantProviderKind.Anthropic ? "assistant.provider.anthropic" : "assistant.provider.openAi");
        CanIncludeSampleRows = s.SendSampleRows && _currentResult?.Invoke() is { Columns.Count: > 0, RowCount: > 0 };
        DisabledReason = s.Enabled ? await MissingAsync(s, ct) : UiText.Get("assistant.disabled");
        IsReady = s.Enabled && DisabledReason.Length == 0;
        ProviderText = IsReady ? UiText.Format("assistant.providerLine", provider, s.Model) : "";
    }

    // A CLI needs a command that exists, an HTTP provider needs a key unless it is local. A bare program name is left to the run, which reports CommandNotFound.
    private async Task<string> MissingAsync(AssistantSettings s, CancellationToken ct)
    {
        if (s.IsCli)
        {
            if (string.IsNullOrWhiteSpace(s.CliCommand))
                return UiText.Get("assistant.cli.needCommand");
            return Path.IsPathRooted(s.CliCommand) && !File.Exists(s.CliCommand) ? UiText.Format("assistant.cli.notFound", Path.GetFileName(s.CliCommand)) : "";
        }

        var hasKey = s.IsLocal || !string.IsNullOrEmpty(await _secrets.GetAsync(SecretKeys.AssistantKey(s.Provider.ToString()), ct));
        return hasKey ? "" : UiText.Get("assistant.noKey");
    }

    /// <summary>Builds the request for the current <see cref="Action"/> and shows it as <see cref="Preview"/>; nothing is sent.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when <see cref="Preview"/> or <see cref="Error"/> is set.</returns>
    public async Task PrepareAsync(CancellationToken ct = default)
    {
        Error = "";
        Preview = null;
        await RefreshAsync(ct);
        if (DisabledReason.Length > 0)
            return;
        var settings = ((await _settings.LoadAsync(ct)).Assistant ?? AssistantSettings.Default);
        var dialect = _profile.Dialect;
        string sql;
        string instruction;
        _fixing = null;
        _pendingUserText = "";
        switch (Action)
        {
            case AssistantAction.Generate:
                sql = "";
                instruction = Prompt.Trim() + "\n\nReply with the SQL in one ```sql block.";
                if (Prompt.Trim().Length == 0)
                    return;
                _pendingUserText = Prompt.Trim();
                break;
            case AssistantAction.Explain:
                sql = RunTarget.Resolve(_editor, dialect) is { Count: > 0 } found ? string.Join("\n", found) : "";
                if (sql.Length == 0)
                {
                    Error = UiText.Get("assistant.noSql");
                    return;
                }

                instruction = "Explain what this SQL does, briefly and in plain words.";
                _pendingUserText = UiText.Get("assistant.entry.explain");
                break;
            default:
                if (_failure() is not { } failure)
                {
                    Error = UiText.Get("assistant.noFailure");
                    return;
                }

                _fixing = failure;
                sql = failure.Sql;
                instruction = FixInstruction(failure, dialect, Redact());
                _pendingUserText = UiText.Format("assistant.entry.fix", failure.Error.Split('\n')[0].Trim());
                break;
        }

        IReadOnlyList<string>? sampleColumns = null;
        List<IReadOnlyList<string?>>? sampleRows = null;
        if (IncludeSampleRows && CanIncludeSampleRows && !Redact() && _currentResult?.Invoke() is { } grid)
        {
            sampleColumns = [.. grid.Columns.Select(c => c.Name)];
            sampleRows = [];
            for (long r = 0; r < Math.Min(grid.RowCount, 5); r++)
                sampleRows.Add([.. grid.Columns.Select((c, i) => CellFormatter.Format(grid.GetCell(r, i), c))]);
        }

        var input = new AssistantContextInput(instruction, dialect.ToString(), "", sql, ReferencedTables(sql, dialect), _schema(), _profile.Environment, Redact(), sampleColumns, sampleRows);
        Preview = AssistantContextBuilder.Build(input, settings, _history);
        _pendingInstruction = instruction;
    }

    private string _pendingInstruction = "";

    // Production connections redact literals by default; the builder does not parse SQL, so the choice is made here.
    private bool Redact() => _profile.Environment == ConnectionEnvironment.Production;

    private static string FixInstruction(AssistantFailure f, DatabaseDialect dialect, bool redact)
    {
        var error = redact ? AssistantContextBuilder.Redact(f.Error) : f.Error;
        var offset = ErrorPositionParser.Parse(dialect, f.Sql, f.Error);
        var line = f.Sql.AsSpan(0, Math.Min(offset, f.Sql.Length)).Count('\n') + 1;
        return $"The statement above failed (error near line {line}): {error}\n\nReply with the corrected statement in one ```sql block, then say briefly what was wrong.";
    }

    // shortcut: only the FROM/JOIN tables of the outer statement; tables inside subqueries come from the foreign-key and name-order fill, upgrade when a real case needs them.
    private static List<string> ReferencedTables(string sql, DatabaseDialect dialect)
    {
        var start = sql.Length - sql.TrimStart().Length;
        var sources = SqlScopeResolver.Resolve(SqlParser.Parse(sql, dialect), start).Sources;
        return [.. sources.Where(s => s.DerivedColumns is null && s.Name.Length > 0).Select(s => s.Schema is null ? s.Name : s.Schema + "." + s.Name)];
    }

    /// <summary>Drops the previewed request without sending it.</summary>
    public void CancelPreview()
    {
        Preview = null;
        IncludeSampleRows = false;
    }

    /// <summary>Sends the previewed request (the user confirmed it) and shows the reply as blocks.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the reply, the error or the cancellation is handled.</returns>
    public async Task SendAsync(CancellationToken ct = default)
    {
        if (Preview is not { } preview || IsBusy)
            return;
        Preview = null;
        IncludeSampleRows = false;
        Error = "";
        Blocks.Clear();
        Diff = [];
        FixProposal = null;
        if (Action == AssistantAction.Generate)
            Prompt = "";
        Entries.Add(new(AssistantEntryKind.User, _pendingUserText, []));
        var pending = new AssistantEntry(AssistantEntryKind.Assistant, "", [], IsPending: true);
        Entries.Add(pending);
        IsBusy = true;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            var settings = preview.Settings;
            var reply = await preview.ConfirmAndSend(_providers(settings), _cts.Token);
            _history.Add(new AssistantMessage("user", _pendingInstruction));
            _history.Add(new AssistantMessage("assistant", reply.Text));
            if (_history.Count > MaxHistoryMessages)
                _history.RemoveRange(0, _history.Count - MaxHistoryMessages);
            OnPropertyChanged(nameof(HistoryCount));
            var blocks = Split(reply.Text);
            foreach (var b in blocks)
                Blocks.Add(b);
            Replace(pending, new(AssistantEntryKind.Assistant, reply.Text, blocks));
            if (Action == AssistantAction.Fix && _fixing is { } f && Blocks.FirstOrDefault(b => b.IsSql) is { } fix)
            {
                Diff = LineDiff.Align(f.Sql, fix.Text);
                FixProposal = fix;
            }

            UpdateStatus(reply);
        }
        catch (OperationCanceledException)
        {
            Replace(pending, new(AssistantEntryKind.System, UiText.Get("assistant.stopped"), []));
        }
        catch (AssistantException ex)
        {
            Replace(pending, new(AssistantEntryKind.System, AssistantErrorText.For(ex, preview.Settings), [], IsError: true));
        }
        finally
        {
            IsBusy = false;
            _cts.Dispose();
            _cts = null;
        }
    }

    // The conversation may have been cleared while the request was in flight.
    private void Replace(AssistantEntry pending, AssistantEntry entry)
    {
        var at = Entries.IndexOf(pending);
        if (at >= 0)
            Entries[at] = entry;
    }

    private void UpdateStatus(AssistantReply reply)
    {
        if (reply.InputTokens is { } i && reply.OutputTokens is { } o)
        {
            _tokensIn += i;
            _tokensOut += o;
            StatusText = UiText.Format("assistant.tokens", i, o, _tokensIn, _tokensOut);
        }
        else
        {
            StatusText = UiText.Get("assistant.tokensUnknown");
        }
    }

    /// <summary>Cancels the request in flight.</summary>
    public void Cancel() => _cts?.Cancel();

    /// <summary>Forgets the conversation ("New conversation"); the panel state stays connected.</summary>
    public void Clear()
    {
        Cancel();
        _history.Clear();
        Blocks.Clear();
        Entries.Clear();
        Preview = null;
        FixProposal = null;
        Diff = [];
        _tokensIn = _tokensOut = 0;
        StatusText = "";
        OnPropertyChanged(nameof(HistoryCount));
    }

    /// <summary>Forgets the conversation and stops following the shared panel state; called when the tab closes.</summary>
    public void Close()
    {
        Clear();
        if (_panel is not null)
            _panel.PropertyChanged -= OnPanelChanged;
    }

    /// <summary>Inserts a block at the caret; the text is not run.</summary>
    /// <param name="block">A block of <see cref="Blocks"/>.</param>
    public void InsertAtCaret(AssistantBlock block)
    {
        var text = _editor.Text;
        var at = Math.Clamp(_editor.CaretOffset, 0, text.Length);
        _editor.Text = text.Insert(at, block.Text);
        _editor.CaretOffset = at + block.Text.Length;
    }

    /// <summary>Replaces the selection by a block, or inserts it at the caret when nothing is selected.</summary>
    /// <param name="block">A block of <see cref="Blocks"/>.</param>
    public void ReplaceSelection(AssistantBlock block)
    {
        var sel = _editor.Selection;
        var text = _editor.Text;
        if (sel.Length == 0 || sel.Start < 0 || sel.End > text.Length)
        {
            InsertAtCaret(block);
            return;
        }

        _editor.Text = text[..sel.Start] + block.Text + text[sel.End..];
        _editor.CaretOffset = sel.Start + block.Text.Length;
    }

    /// <summary>Puts a block on the clipboard.</summary>
    /// <param name="block">A block of <see cref="Blocks"/>.</param>
    public void Copy(AssistantBlock block) => _copy?.Invoke(block.Text);

    /// <summary>Replaces the failed statement in the editor by the fix, as one text change (one undo step).</summary>
    /// <param name="block">The SQL block proposed as the fix.</param>
    /// <returns><see langword="true"/> when the statement was found and replaced.</returns>
    public bool Apply(AssistantBlock block)
    {
        if (_fixing is not { } f)
            return false;
        var text = _editor.Text;
        var at = text.IndexOf(f.Sql, StringComparison.Ordinal);
        if (at < 0)
        {
            Error = UiText.Get("assistant.changed");
            return false;
        }

        _editor.Text = text[..at] + block.Text + text[(at + f.Sql.Length)..];
        _editor.CaretOffset = at + block.Text.Length;
        return true;
    }

    /// <summary>Splits a reply into prose and fenced SQL blocks, so each block can be offered on its own.</summary>
    /// <param name="reply">The reply text.</param>
    /// <returns>The blocks in reply order.</returns>
    public static IReadOnlyList<AssistantBlock> Split(string reply)
    {
        List<AssistantBlock> blocks = [];
        var parts = reply.Split("```");
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var sql = i % 2 == 1 && i < parts.Length - 1;
            if (sql)
            {
                // Drop the language tag on the fence line.
                var nl = part.IndexOf('\n');
                part = nl >= 0 && part.AsSpan(0, nl).Trim().IndexOf(' ') < 0 ? part[(nl + 1)..] : part;
            }

            part = part.Trim();
            if (part.Length > 0)
                blocks.Add(new AssistantBlock(part, sql));
        }

        return blocks;
    }
}
