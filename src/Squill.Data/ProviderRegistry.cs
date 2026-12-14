using Squill.Core;

namespace Squill.Data;

/// <summary>Maps each dialect to the provider that serves it.</summary>
public sealed class ProviderRegistry
{
    private readonly Dictionary<DatabaseDialect, IDatabaseProvider> _providers = [];

    /// <summary>Adds a provider; a second provider for the same dialect throws <see cref="InvalidOperationException"/>.</summary>
    public void Register(IDatabaseProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (!_providers.TryAdd(provider.Dialect, provider))
            throw new InvalidOperationException($"A provider is already registered for {provider.Dialect}.");
    }

    /// <summary>Wraps the provider of a dialect with a decorator, when one is registered.</summary>
    /// <param name="dialect">The dialect whose provider is wrapped.</param>
    /// <param name="decorate">Builds the decorator from the registered provider.</param>
    /// <returns><see langword="true"/> when a provider was registered for the dialect and is now wrapped.</returns>
    public bool Wrap(DatabaseDialect dialect, Func<IDatabaseProvider, IDatabaseProvider> decorate)
    {
        ArgumentNullException.ThrowIfNull(decorate);
        if (!_providers.TryGetValue(dialect, out var inner))
            return false;
        _providers[dialect] = decorate(inner);
        return true;
    }

    /// <summary>Returns the provider for the dialect, or throws <see cref="NotSupportedException"/>.</summary>
    public IDatabaseProvider Get(DatabaseDialect dialect) =>
        _providers.TryGetValue(dialect, out var provider)
            ? provider
            : throw new NotSupportedException($"No provider is registered for {dialect}.");
}
