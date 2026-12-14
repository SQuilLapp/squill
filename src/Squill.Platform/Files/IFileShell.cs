namespace Squill.Platform.Files;

/// <summary>The operating system's file manager features the Files panel needs.</summary>
public interface IFileShell
{
    /// <summary>Moves a file or folder to the recycle bin; it is never deleted permanently.</summary>
    /// <param name="path">Full path of the file or folder.</param>
    /// <exception cref="IOException">The item cannot be moved to the recycle bin.</exception>
    void Trash(string path);

    /// <summary>Shows a file or folder in the system file manager.</summary>
    /// <param name="path">Full path of the file or folder.</param>
    void Reveal(string path);
}
