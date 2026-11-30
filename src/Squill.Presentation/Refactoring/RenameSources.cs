using Squill.Platform.Storage;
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
