using Squill.Presentation.Compare;

namespace Squill.Presentation.Panels;

/// <summary>A diff tab of a script file against its text in <c>HEAD</c>; the heads draw the aligned rows.</summary>
/// <param name="path">Full path of the file.</param>
/// <param name="title">The tab title.</param>
/// <param name="head">The committed text (left side).</param>
/// <param name="current">The text on disk (right side).</param>
public sealed class GitDiffViewModel(string path, string title, string head, string current) : ViewModelBase
{
    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the tab title.</summary>
    public string Title { get; } = title;

    /// <summary>Gets the aligned rows: <c>HEAD</c> on the source side, the file on disk on the target side.</summary>
    public IReadOnlyList<AlignedLine> Rows { get; } = LineDiff.Align(head, current);
}
