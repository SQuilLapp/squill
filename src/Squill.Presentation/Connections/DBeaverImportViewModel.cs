using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Platform.Import.DBeaver;
using Squill.Platform.Profiles;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Connections;

/// <summary>One line of the DBeaver import preview.</summary>
public sealed partial class DBeaverImportRowViewModel : ViewModelBase
{
    internal DBeaverImportRowViewModel(DBeaverImportEntry entry, bool exists)
    {
        Entry = entry;
        Exists = exists;
        Name = entry.Name;
        CanSelect = entry.Profile is not null;
        IsSelected = CanSelect && !exists;
        if (entry.Profile is { } p)
        {
            Engine = EngineName(p);
            Target = p.FilePath is { Length: > 0 } file ? file : $"{p.Host}:{p.Port}/{p.Database}";
            Status = UiText.Get(exists ? "connections.importDBeaver.status.exists" : "connections.importDBeaver.status.ready");
        }
        else
        {
            Status = UiText.Get("connections.importDBeaver.status.unmapped");
        }

        IEnumerable<string> lines = entry.UnmappedReason is { } reason ? [Describe(reason), .. entry.Notes.Select(Describe)] : entry.Notes.Select(Describe);
        Notes = string.Join(" ", lines);
    }

    internal const string CodeKeyPrefix = "connections.importDBeaver.code.";

    internal DBeaverImportEntry Entry { get; }

    internal bool Exists { get; }

    /// <summary>Gets the DBeaver connection name.</summary>
    public string Name { get; }

    /// <summary>Gets the engine name, empty for an unmapped entry.</summary>
    public string Engine { get; } = "";

    /// <summary>Gets the host, port and database, or the file path; empty for an unmapped entry.</summary>
    public string Target { get; } = "";

    /// <summary>Gets the localized status: ready, already exists or cannot be imported.</summary>
    public string Status { get; }

    /// <summary>Gets the localized reason and notes about what is not imported.</summary>
    public string Notes { get; }

    /// <summary>Gets whether the row can be ticked: false for an unmapped entry, which the import ignores even if <see cref="IsSelected"/> is set.</summary>
    public bool CanSelect { get; }

    /// <summary>Gets or sets whether the connection is created by the import.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    private static string EngineName(ConnectionProfile p) => p.Dialect switch
    {
        DatabaseDialect.PostgreSql => "PostgreSQL",
        DatabaseDialect.MySql => p.MariaDb ? "MariaDB" : "MySQL",
        DatabaseDialect.SqlServer => "SQL Server",
        DatabaseDialect.Sqlite => "SQLite",
        DatabaseDialect.Oracle => "Oracle",
        DatabaseDialect.Informix => "Informix",
        DatabaseDialect.ClickHouse => "ClickHouse",
        _ => "",
    };

    // A note is "code" or "code:detail".
    private static string Describe(string note)
    {
        var colon = note.IndexOf(':');
        var code = colon < 0 ? note : note[..colon];
        return UiText.Format(CodeKeyPrefix + code, colon < 0 ? "" : note[(colon + 1)..]);
    }
}

/// <summary>Previews the connections read from a DBeaver export and creates the ticked ones.</summary>
public sealed partial class DBeaverImportViewModel : ViewModelBase
{
    private readonly IProfileStore _store;
    private readonly Func<CancellationToken, Task> _reload;

    /// <summary>Creates the preview.</summary>
    /// <param name="entries">What <see cref="DBeaverProfileReader"/> read.</param>
    /// <param name="existing">The stored profiles, read once, used to flag duplicates.</param>
    /// <param name="store">Where the new profiles are saved, without any secret.</param>
    /// <param name="reload">Reloads the connection list after the import.</param>
    public DBeaverImportViewModel(IReadOnlyList<DBeaverImportEntry> entries, IReadOnlyList<ConnectionProfile> existing, IProfileStore store, Func<CancellationToken, Task> reload)
    {
        _store = store;
        _reload = reload;
        var keys = existing.Select(Key).ToHashSet();
        foreach (var entry in entries)
        {
            var row = new DBeaverImportRowViewModel(entry, entry.Profile is { } p && keys.Contains(Key(p)));
            row.PropertyChanged += OnRowChanged;
            Rows.Add(row);
        }

        SelectedCount = Rows.Count(r => r.CanSelect && r.IsSelected);
    }

    /// <summary>Raised when the user cancels or closes; the head closes its window.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Gets one row per DBeaver connection, in file order.</summary>
    public ObservableCollection<DBeaverImportRowViewModel> Rows { get; } = [];

    /// <summary>Gets the number of ticked rows.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial int SelectedCount { get; private set; }

    /// <summary>Gets the localized outcome, empty until the import ran.</summary>
    [ObservableProperty]
    public partial string Result { get; private set; } = "";

    private static (DatabaseDialect, string?, int?, string?, string?) Key(ConnectionProfile p) =>
        (p.Dialect, p.Host?.ToUpperInvariant(), p.Port, p.Database, p.FilePath);

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DBeaverImportRowViewModel.IsSelected))
            SelectedCount = Rows.Count(r => r.CanSelect && r.IsSelected);
    }

    private bool HasSelection() => SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ImportAsync(CancellationToken ct)
    {
        var created = 0;
        foreach (var row in Rows.Where(r => r.CanSelect && r.IsSelected).ToList())
        {
            var profile = row.Entry.Profile!;
            if (row.Exists)
                profile = profile with { Name = UiText.Format("connections.importDBeaver.copyName", profile.Name) };
            await _store.SaveAsync(profile, null, null, ct);
            row.IsSelected = false;
            created++;
        }

        Result = UiText.FormatPlural("connections.importDBeaver.result", created, Rows.Count - created);
        await _reload(ct);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
