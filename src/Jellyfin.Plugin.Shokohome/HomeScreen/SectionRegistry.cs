namespace Jellyfin.Plugin.Shokohome.HomeScreen;

/// <summary>
/// Holds all registered section providers in registration order (which is the default layout order).
/// </summary>
public sealed class SectionRegistry
{
    private readonly List<ISectionProvider> _providers;
    private readonly Dictionary<string, ISectionProvider> _byId;

    public SectionRegistry(IEnumerable<ISectionProvider> providers)
    {
        _providers = providers.ToList();
        _byId = new Dictionary<string, ISectionProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var provider in _providers)
        {
            if (!_byId.TryAdd(provider.Id, provider))
            {
                throw new InvalidOperationException($"Duplicate section provider id '{provider.Id}'.");
            }
        }
    }

    public IReadOnlyList<ISectionProvider> Providers => _providers;

    public ISectionProvider? Get(string? id)
    {
        return id is not null && _byId.TryGetValue(id, out var provider) ? provider : null;
    }
}
