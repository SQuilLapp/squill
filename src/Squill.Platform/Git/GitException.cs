namespace Squill.Platform.Git;

/// <summary>A Git command failed, timed out, or could not be started; the message carries the error text of Git.</summary>
public sealed class GitException : Exception
{
    /// <summary>Initializes an empty exception.</summary>
    public GitException()
    {
    }

    /// <summary>Initializes the exception with the error text of Git.</summary>
    /// <param name="message">What Git reported.</param>
    public GitException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with the error text of Git and its cause.</summary>
    /// <param name="message">What Git reported.</param>
    /// <param name="innerException">The cause.</param>
    public GitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
