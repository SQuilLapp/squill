namespace Squill.Core.Security;

/// <summary>What a <see cref="RoleChange"/> does.</summary>
public enum RoleChangeKind
{
    /// <summary>Create a role, or a login and its user.</summary>
    Create,

    /// <summary>Change attributes of an existing role.</summary>
    Alter,

    /// <summary>Remove a role, or a login and its user.</summary>
    Drop,

    /// <summary>Make <see cref="RoleChange.Member"/> a member of <see cref="RoleChange.Name"/>.</summary>
    AddMember,

    /// <summary>Remove <see cref="RoleChange.Member"/> from <see cref="RoleChange.Name"/>.</summary>
    RemoveMember,
}

/// <summary>One pending change to a user or a role. Unset (<see langword="null"/>) attributes are left alone by <see cref="RoleChangeKind.Alter"/>.</summary>
/// <param name="Kind">What the change does.</param>
/// <param name="Name">The role or user name (the group for a membership change).</param>
public sealed record RoleChange(RoleChangeKind Kind, string Name)
{
    /// <summary>Whether the role can log in. On SQL Server a login with its user (<see langword="true"/>) or a database role; on <see cref="RoleChangeKind.Drop"/> it tells which of the two to drop.</summary>
    public bool? CanLogin { get; init; }

    /// <summary>The new password; never logged, written as a literal only in the executable script and masked in the preview.</summary>
    public string? Password { get; init; }

    /// <summary>Superuser (PostgreSQL), or membership of the <c>sysadmin</c> server role (SQL Server).</summary>
    public bool? Superuser { get; init; }

    /// <summary>May create databases (PostgreSQL only).</summary>
    public bool? CreateDb { get; init; }

    /// <summary>May create roles (PostgreSQL only).</summary>
    public bool? CreateRole { get; init; }

    /// <summary>The password expiry (PostgreSQL only).</summary>
    public DateTime? ValidUntil { get; init; }

    /// <summary>The connection limit (PostgreSQL <c>CONNECTION LIMIT</c>, MySQL <c>MAX_USER_CONNECTIONS</c>).</summary>
    public int? ConnectionLimit { get; init; }

    /// <summary>The host part of a MySQL account (<c>'name'@'host'</c>); <see langword="null"/> means any host (<c>%</c>) for an account and no host for a role.</summary>
    public string? Host { get; init; }

    /// <summary>The member of a membership change.</summary>
    public string? Member { get; init; }

    /// <summary>The host part of <see cref="Member"/> (MySQL).</summary>
    public string? MemberHost { get; init; }
}
