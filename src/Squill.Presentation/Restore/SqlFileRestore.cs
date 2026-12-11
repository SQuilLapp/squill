using Squill.Platform.Settings;
using Squill.Presentation.Workspace;

namespace Squill.Presentation.Restore;

/// <summary>Restores a <c>.sql</c> file through the script runner.</summary>
public static class SqlFileRestore
{
    /// <summary>Opens the file in a query tab of the active connection with the <see cref="ScriptRunPolicy.Ask"/> policy; the production confirmation of the run applies as for any script.</summary>
    /// <param name="workspace">The workspace whose active connection receives the restore.</param>
    /// <param name="path">The SQL file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>A task that completes when the file is loaded; the user then runs the script.</returns>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task OpenAsync(WorkspaceViewModel workspace, string path, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        await workspace.OpenScriptFileAsync(path, ct);
        if (workspace.ActiveTab is { } tab)
            tab.ScriptPolicy = ScriptRunPolicy.Ask;
    }
}
