using System.Security.Cryptography;
using System.Text;
using Squill.Platform.Lifecycle;
using Squill.Presentation.Localization;

namespace Squill.Presentation.Licensing;

/// <summary>Shows IBM's <c>clidriver</c> licence once and remembers the acceptance in <c>install-state.json</c>, keyed by the text's SHA-256 so a changed licence is shown again.</summary>
/// <param name="state">The install state file.</param>
/// <param name="currentVersion">Version of the running build.</param>
/// <param name="dialogs">Shows the licence.</param>
/// <param name="licencePath">Path of <c>Lic_en.txt</c>; <see langword="null"/> uses <see cref="DefaultLicencePath"/>.</param>
public sealed class IbmLicenceGate(InstallStateStore state, string currentVersion, IDialogService dialogs, string? licencePath = null)
{
    /// <summary>Gets the licence file next to the driver: in <c>SQUILL_CLIDRIVER</c> when set, else the <c>clidriver</c> folder of the executable.</summary>
    public static string DefaultLicencePath()
    {
        var configured = Environment.GetEnvironmentVariable("SQUILL_CLIDRIVER");
        var folder = string.IsNullOrWhiteSpace(configured) ? Path.Combine(AppContext.BaseDirectory, "clidriver") : configured;
        return Path.Combine(folder, "license", "Lic_en.txt");
    }

    /// <summary>Makes sure the user accepted the licence, showing it when needed.</summary>
    /// <returns>A task that completes once the licence is accepted.</returns>
    /// <exception cref="InvalidOperationException">The user declined; the message says why no Informix connection opens.</exception>
    /// <exception cref="FileNotFoundException">The licence file is missing, so it cannot be shown and the driver is not used.</exception>
    public async ValueTask EnsureAcceptedAsync()
    {
        var path = licencePath ?? DefaultLicencePath();
        var bytes = await File.ReadAllBytesAsync(path);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        if (state.IsIbmLicenceAccepted(hash))
            return;
        if (!await dialogs.ConfirmLicenceAsync(UiText.Get("ibmLicence.title"), Encoding.UTF8.GetString(bytes)))
            throw new InvalidOperationException(UiText.Get("ibmLicence.declined"));
        state.AcceptIbmLicence(hash, currentVersion);
    }
}
