using Squill.Platform.Storage;
using Squill.Presentation.Panels;
using Squill.Presentation.Localization;
using Squill.Presentation.Query;

namespace Squill.Presentation.Refactoring;

/// <summary>The query tabs of one connection; each edited text is one assignment of the editor text, so one undo step.</summary>
/// <param name="tabs">The tabs to offer, already limited to the renamed connection.</param>
public sealed class OpenTabsRenameSource(IReadOnlyList<QueryTabViewModel> tabs) : IRenameSource
{
    /// <inheritdoc />
    public string Name => UiText.Get("rename.scope.tabs");

    /// <inheritdoc />
    public ValueTask<IReadOnlyList<RenameDocument>> ListAsync(CancellationToken ct) =>
        ValueTask.FromResult<IReadOnlyList<RenameDocument>>([.. tabs.Select(t => new RenameDocument(
            t.Title, t.Editor.Text, (text, _) =>
            {
                t.Editor.Text = text;
                return ValueTask.CompletedTask;
            }))]);
}

/// <summary>The saved snippets.</summary>
/// <param name="store">The snippet store.</param>
public sealed class SnippetsRenameSource(ISnippetStore store) : IRenameSource
{
    /// <inheritdoc />
    public string Name => UiText.Get("rename.scope.snippets");

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RenameDocument>> ListAsync(CancellationToken ct) =>
        [.. (await store.ListAsync(ct)).Select(s => new RenameDocument(s.Name, s.Sql, (text, token) => store.SaveAsync(s with { Sql = text }, token)))];
}

/// <summary>The <c>.sql</c> files under the script folders of the Files panel; a file that is open with unsaved changes is edited in its tab, any other on disk.</summary>
/// <param name="roots">The script folders.</param>
/// <param name="tabs">The open query tabs, to tell which files are open.</param>
public sealed class ScriptFilesRenameSource(IReadOnlyList<string> roots, IReadOnlyList<QueryTabViewModel> tabs) : IRenameSource
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <inheritdoc />
    public string Name => UiText.Get("rename.scope.files");

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<RenameDocument>> ListAsync(CancellationToken ct)
    {
        List<RenameDocument> documents = [];
        foreach (var path in ScriptTree.AllFiles(roots, ScriptTree.MaxEntries))
        {
            ct.ThrowIfCancellationRequested();
            var open = tabs.FirstOrDefault(t => t.FilePath is { } p && string.Equals(p, path, PathComparison));
            if (open is { IsModified: true })
            {
                documents.Add(new(open.Title, open.Editor.Text, (text, _) =>
                {
                    open.Editor.Text = text;
                    return ValueTask.CompletedTask;
                }));
                continue;
            }

            try
            {
                var file = await Squill.Platform.Files.ScriptFileIo.ReadAsync(path, ct);
                var lineEnding = file.LineEnding;
                documents.Add(new(Path.GetFileName(path), file.Text, async (text, token) =>
                    await Squill.Platform.Files.ScriptFileIo.WriteAsync(path, text, lineEnding, token)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // An unreadable file is simply not offered.
            }
        }

        return documents;
    }
}
