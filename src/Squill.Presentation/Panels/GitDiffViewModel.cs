using Squill.Presentation.Compare;

namespace Squill.Presentation.Panels;

/// <summary>A diff tab of a script file against its text in <c>HEAD</c>; the heads draw the aligned rows.</summary>
/// <param name="path">Full path of the file.</param>
/// <param name="title">The tab title.</param>
/// <param name="head">The committed text (left side).</param>
/// <param name="current">The text on disk (right side).</param>
/// <param name="restore">Puts the left side back as the script text (a local history version); <see langword="null"/> for a diff with nothing to restore.</param>
public sealed class GitDiffViewModel(string path, string title, string head, string current, Func<Task>? restore = null) : ViewModelBase
{
    /// <summary>Gets whether the heads show a Restore button.</summary>
    public bool CanRestore => restore is not null;

    /// <summary>Gets the command behind the Restore button; does nothing when <see cref="CanRestore"/> is <see langword="false"/>.</summary>
    public System.Windows.Input.ICommand RestoreCommand { get; } = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => restore?.Invoke() ?? Task.CompletedTask);

    /// <summary>Gets the full path of the file.</summary>
    public string Path { get; } = path;

    /// <summary>Gets the tab title.</summary>
    public string Title { get; } = title;

    /// <summary>Gets a unified view of <see cref="Rows"/>: each line prefixed with <c>-</c> (only in <c>HEAD</c>), <c>+</c> (only on disk) or a space; the heads show it read-only in a mono text view.</summary>
    public string UnifiedText => string.Join('\n', Rows.Select(r => r.Mark switch
    {
        LineMark.SourceOnly => "- " + r.SourceText,
        LineMark.TargetOnly => "+ " + r.TargetText,
        LineMark.Changed => "- " + r.SourceText + "\n+ " + r.TargetText,
        _ => "  " + r.SourceText,
    }));

    /// <summary>Gets the aligned rows: <c>HEAD</c> on the source side, the file on disk on the target side.</summary>
    public IReadOnlyList<AlignedLine> Rows { get; } = LineDiff.Align(head, current);
}
