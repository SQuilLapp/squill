namespace Squill.Platform.Import.DBeaver;

/// <summary>Stable codes for the reasons and notes of a DBeaver import, translated by the presentation layer.</summary>
public static class DBeaverImportCodes
{
    /// <summary>The file is neither a valid zip archive nor valid JSON.</summary>
    public const string InvalidFile = "invalidFile";

    /// <summary>Reason: the provider or driver has no SQuilL dialect; the notes hold <c>provider:x</c> and <c>driver:y</c>.</summary>
    public const string UnsupportedDriver = "unsupportedDriver";

    /// <summary>Reason: the entry could not be read.</summary>
    public const string InvalidEntry = "invalidEntry";

    /// <summary>Note: DBeaver had saved a password; it is never imported.</summary>
    public const string PasswordNotImported = "passwordNotImported";

    /// <summary>Note: TLS settings were dropped.</summary>
    public const string TlsDropped = "tlsDropped";

    /// <summary>Note: bootstrap queries were dropped.</summary>
    public const string BootstrapDropped = "bootstrapDropped";

    /// <summary>Note: a network handler other than SSH or SOCKS was dropped; followed by <c>handler:x</c>.</summary>
    public const string UnknownHandler = "unknownHandler";

    /// <summary>Note: the SSH tunnel had no host and was dropped.</summary>
    public const string SshIncomplete = "sshIncomplete";
}
