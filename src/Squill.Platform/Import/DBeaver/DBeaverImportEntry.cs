using Squill.Core;

namespace Squill.Platform.Import.DBeaver;

/// <summary>One DBeaver connection read from an export.</summary>
/// <param name="SourceId">The DBeaver connection key.</param>
/// <param name="Name">The DBeaver connection name.</param>
/// <param name="Profile">The mapped profile, or null when <paramref name="UnmappedReason"/> is set.</param>
/// <param name="Notes">Codes of what was dropped, see <see cref="DBeaverImportCodes"/>.</param>
/// <param name="UnmappedReason">Code of why the entry cannot be mapped; null when mapped.</param>
public sealed record DBeaverImportEntry(
    string SourceId,
    string Name,
    ConnectionProfile? Profile,
    IReadOnlyList<string> Notes,
    string? UnmappedReason);
