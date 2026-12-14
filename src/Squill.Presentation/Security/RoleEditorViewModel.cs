using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Squill.Core;
using Squill.Core.Security;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Security;

/// <summary>
/// The editor of one user or role: the attributes the engine knows, the password typed twice, and the member and member-of lists.
/// It builds the <see cref="RoleChange"/> list the security tab adds to its pending script; it never touches the database.
/// </summary>
public sealed partial class RoleEditorViewModel : ViewModelBase
{
    private readonly RoleInfo? _existing;
    private readonly DatabaseDialect _dialect;
    private readonly Action<IReadOnlyList<RoleChange>> _accept;
    private readonly Action _cancel;

    internal RoleEditorViewModel(DatabaseDialect dialect, RoleInfo? existing, bool canLogin, Action<IReadOnlyList<RoleChange>> accept, Action cancel)
    {
        _dialect = dialect;
        _existing = existing;
        _accept = accept;
        _cancel = cancel;
        Name = existing?.Name ?? "";
        Host = existing?.Host ?? "";
        CanLogin = existing?.CanLogin ?? canLogin;
        Superuser = existing?.IsSuperuser ?? false;
        Members = [.. existing?.Members ?? []];
        MemberOf = [.. existing?.MemberOf ?? []];
    }

    /// <summary>Gets a value indicating whether the editor creates a role (the name can be typed) rather than alters one.</summary>
    public bool IsNew => _existing is null;

    /// <summary>Gets or sets the role or user name.</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>Gets or sets the MySQL host part; empty means any host.</summary>
    [ObservableProperty]
    public partial string Host { get; set; }

    /// <summary>Gets or sets whether the role can log in (a user rather than a group).</summary>
    [ObservableProperty]
    public partial bool CanLogin { get; set; }

    /// <summary>Gets or sets the new password; empty leaves it alone (or unset on creation).</summary>
    [ObservableProperty]
    public partial string Password { get; set; } = "";

    /// <summary>Gets or sets the password typed a second time.</summary>
    [ObservableProperty]
    public partial string PasswordConfirm { get; set; } = "";

    /// <summary>Gets or sets whether the role is a superuser (PostgreSQL) or a <c>sysadmin</c> (SQL Server).</summary>
    [ObservableProperty]
    public partial bool Superuser { get; set; }

    /// <summary>Gets or sets whether the role may create databases (PostgreSQL); <see langword="null"/> leaves the default.</summary>
    [ObservableProperty]
    public partial bool? CreateDb { get; set; }

    /// <summary>Gets or sets whether the role may create roles (PostgreSQL); <see langword="null"/> leaves the default.</summary>
    [ObservableProperty]
    public partial bool? CreateRole { get; set; }

    /// <summary>Gets or sets the password expiry (PostgreSQL).</summary>
    [ObservableProperty]
    public partial DateTime? ValidUntil { get; set; }

    /// <summary>Gets or sets the connection limit (PostgreSQL, MySQL).</summary>
    [ObservableProperty]
    public partial int? ConnectionLimit { get; set; }

    /// <summary>Gets or sets the message of the last failed validation; empty when none.</summary>
    [ObservableProperty]
    public partial string Error { get; set; } = "";

    /// <summary>Gets the roles that are members of this one.</summary>
    public ObservableCollection<string> Members { get; }

    /// <summary>Gets the roles this one is a member of.</summary>
    public ObservableCollection<string> MemberOf { get; }

    /// <summary>Gets whether the host field applies (MySQL).</summary>
    public bool ShowHost => _dialect == DatabaseDialect.MySql;

    /// <summary>Gets whether the superuser box applies (PostgreSQL, SQL Server).</summary>
    public bool ShowSuperuser => _dialect != DatabaseDialect.MySql;

    /// <summary>Gets whether the create-database, create-role and expiry fields apply (PostgreSQL).</summary>
    public bool ShowPostgresOptions => _dialect == DatabaseDialect.PostgreSql;

    /// <summary>Gets whether the connection limit applies (PostgreSQL, MySQL).</summary>
    public bool ShowConnectionLimit => _dialect != DatabaseDialect.SqlServer;

    /// <summary>Gets whether a password can be set: only a role that logs in has one.</summary>
    public bool ShowPassword => CanLogin;

    partial void OnCanLoginChanged(bool value) => OnPropertyChanged(nameof(ShowPassword));

    /// <summary>Adds a member; ignored when already listed.</summary>
    /// <param name="member">The role, <c>name</c> or MySQL <c>name@host</c>.</param>
    public void AddMember(string member) => AddTo(Members, member);

    /// <summary>Removes a member.</summary>
    /// <param name="member">The role as listed.</param>
    public void RemoveMember(string member) => Members.Remove(member);

    /// <summary>Makes this role a member of a group; ignored when already listed.</summary>
    /// <param name="group">The group, <c>name</c> or MySQL <c>name@host</c>.</param>
    public void AddMemberOf(string group) => AddTo(MemberOf, group);

    /// <summary>Removes this role from a group.</summary>
    /// <param name="group">The group as listed.</param>
    public void RemoveMemberOf(string group) => MemberOf.Remove(group);

    private static void AddTo(ObservableCollection<string> list, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (!list.Contains(value))
            list.Add(value);
    }

    /// <summary>Checks the fields.</summary>
    /// <returns>The localized problem, or an empty text when the editor can be accepted.</returns>
    public string Validate() =>
        Name.Trim().Length == 0 ? UiText.Get("security.editor.nameRequired")
        : Password != PasswordConfirm ? UiText.Get("security.editor.passwordMismatch")
        : Password.Contains('\n') || Password.Contains('\r') ? UiText.Get("security.editor.passwordLine")
        : "";

    /// <summary>Builds the changes: a create or an alter of the changed attributes, then the membership additions and removals.</summary>
    /// <returns>The changes, in the order to run.</returns>
    public IReadOnlyList<RoleChange> BuildChanges()
    {
        var name = Name.Trim();
        var host = Host.Trim().Length == 0 || !ShowHost ? null : Host.Trim();
        var changes = new List<RoleChange>();
        var password = Password.Length == 0 ? null : Password;
        if (_existing is null)
        {
            changes.Add(new RoleChange(RoleChangeKind.Create, name)
            {
                CanLogin = CanLogin,
                Password = CanLogin ? password : null,
                Superuser = Superuser ? true : null,
                CreateDb = CreateDb,
                CreateRole = CreateRole,
                ValidUntil = ValidUntil,
                ConnectionLimit = ConnectionLimit,
                Host = host,
            });
        }
        else
        {
            var alter = new RoleChange(RoleChangeKind.Alter, name)
            {
                CanLogin = CanLogin == _existing.CanLogin ? null : CanLogin,
                Password = password,
                Superuser = Superuser == _existing.IsSuperuser ? null : Superuser,
                CreateDb = CreateDb,
                CreateRole = CreateRole,
                ValidUntil = ValidUntil,
                ConnectionLimit = ConnectionLimit,
                Host = _existing.Host,
            };
            if (alter.CanLogin is not null || alter.Password is not null || alter.Superuser is not null || alter.CreateDb is not null
                || alter.CreateRole is not null || alter.ValidUntil is not null || alter.ConnectionLimit is not null)
            {
                changes.Add(alter);
            }
        }

        var selfHost = _existing?.Host ?? host;
        IReadOnlyList<string> members = _existing?.Members ?? [];
        IReadOnlyList<string> memberOf = _existing?.MemberOf ?? [];
        foreach (var m in Members.Except(members))
            changes.Add(Membership(RoleChangeKind.AddMember, name, selfHost, m, group: false));
        foreach (var m in members.Except(Members))
            changes.Add(Membership(RoleChangeKind.RemoveMember, name, selfHost, m, group: false));
        foreach (var g in MemberOf.Except(memberOf))
            changes.Add(Membership(RoleChangeKind.AddMember, name, selfHost, g, group: true));
        foreach (var g in memberOf.Except(MemberOf))
            changes.Add(Membership(RoleChangeKind.RemoveMember, name, selfHost, g, group: true));
        return changes;
    }

    // An entry is `name`, or on MySQL `name@host`; `group` tells whether the entry is the group (this role is its member).
    private RoleChange Membership(RoleChangeKind kind, string self, string? selfHost, string entry, bool group)
    {
        string other = entry;
        string? otherHost = null;
        if (_dialect == DatabaseDialect.MySql && entry.LastIndexOf('@') is > 0 and var at)
        {
            other = entry[..at];
            otherHost = entry[(at + 1)..];
        }

        return group
            ? new RoleChange(kind, other) { Host = otherHost, Member = self, MemberHost = selfHost }
            : new RoleChange(kind, self) { Host = selfHost, Member = other, MemberHost = otherHost };
    }

    /// <summary>Validates, then hands the changes to the security tab.</summary>
    [RelayCommand]
    private void Accept()
    {
        Error = Validate();
        if (Error.Length == 0)
            _accept(BuildChanges());
    }

    /// <summary>Closes the editor without changes.</summary>
    [RelayCommand]
    private void Cancel() => _cancel();
}
