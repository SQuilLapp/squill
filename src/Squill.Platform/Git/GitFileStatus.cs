namespace Squill.Platform.Git;

/// <summary>A changed or untracked file of a Git working tree.</summary>
/// <param name="Path">Full path of the file.</param>
/// <param name="Letter">The status letter shown to the user: <c>M</c> modified, <c>A</c> added, <c>D</c> deleted, <c>R</c> renamed, <c>U</c> conflict, <c>?</c> untracked.</param>
public sealed record GitFileStatus(string Path, char Letter);

/// <summary>The state of the Git working tree that holds a script folder.</summary>
/// <param name="TopLevel">Full path of the working tree root.</param>
/// <param name="Files">The files that differ from <c>HEAD</c>, including untracked ones.</param>
public sealed record GitStatus(string TopLevel, IReadOnlyList<GitFileStatus> Files);
