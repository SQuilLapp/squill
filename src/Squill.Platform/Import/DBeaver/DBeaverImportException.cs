namespace Squill.Platform.Import.DBeaver;

/// <summary>Raised when a file given to <see cref="DBeaverProfileReader"/> is not a readable DBeaver export.</summary>
/// <param name="message">Plain English text for logs.</param>
public sealed class DBeaverImportException(string message) : Exception(message)
{
    /// <summary>Gets the code the UI translates, always <see cref="DBeaverImportCodes.InvalidFile"/>.</summary>
    public string Code { get; } = DBeaverImportCodes.InvalidFile;
}
