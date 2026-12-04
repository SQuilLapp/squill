using Squill.Core;
using Squill.Data;

namespace Squill.Presentation.Licensing;

/// <summary>Decorates the Informix provider so no connection opens before <see cref="IbmLicenceGate"/> accepted the IBM licence.</summary>
/// <param name="inner">The real provider.</param>
/// <param name="gate">The licence gate.</param>
public sealed class IbmLicenceGatedProvider(IDatabaseProvider inner, IbmLicenceGate gate) : IDatabaseProvider
{
    /// <inheritdoc />
    public DatabaseDialect Dialect => inner.Dialect;

    /// <inheritdoc />
    public async ValueTask<IDatabaseConnection> OpenAsync(ConnectionProfile profile, string? password, CancellationToken cancellationToken)
    {
        await gate.EnsureAcceptedAsync();
        return await inner.OpenAsync(profile, password, cancellationToken);
    }
}
