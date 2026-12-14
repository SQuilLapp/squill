using Squill.Core;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Sessions;

/// <summary>Tells which engines SQuilL only reads from, so every write entry can refuse with the same reason.</summary>
public static class ReadOnlyEngine
{
    /// <summary>Gets why an engine is read-only.</summary>
    /// <param name="dialect">The engine of the connection.</param>
    /// <returns>The user-facing reason, or <see langword="null"/> when writes are allowed.</returns>
    public static string? Reason(DatabaseDialect dialect) =>
        dialect == DatabaseDialect.ClickHouse ? UiText.Get("engine.readOnly.clickhouse") : null;
}
