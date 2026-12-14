namespace Squill.Platform.Git;

/// <summary>The few Git operations the Files panel needs: status, the committed text of a file, and a commit.</summary>
public interface IGitClient
{
    /// <summary>Gets whether a <c>git</c> executable was found on <c>PATH</c>; when not, the Git features stay hidden.</summary>
    bool IsAvailable { get; }

    /// <summary>Reads the status of the working tree that contains a folder.</summary>
    /// <param name="root">A folder inside a working tree.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The status, or <see langword="null"/> when Git is missing or the folder is not inside a working tree.</returns>
    Task<GitStatus?> StatusAsync(string root, CancellationToken ct);

    /// <summary>Reads a file as committed in <c>HEAD</c>.</summary>
    /// <param name="path">Full path of a file inside a working tree.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The committed text, or <see langword="null"/> when <c>HEAD</c> has no such file.</returns>
    /// <exception cref="GitException">Git failed or timed out.</exception>
    Task<string?> ShowHeadAsync(string path, CancellationToken ct);

    /// <summary>Stages the given files and commits only them with the Git configuration of the user (identity, signing, hooks).</summary>
    /// <param name="root">A folder inside the working tree.</param>
    /// <param name="paths">Full paths of the files to commit.</param>
    /// <param name="message">The commit message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the commit exists.</returns>
    /// <exception cref="GitException">Git refused, a hook failed, or the command timed out; the message is stderr of Git.</exception>
    Task CommitAsync(string root, IReadOnlyList<string> paths, string message, CancellationToken ct);
}
