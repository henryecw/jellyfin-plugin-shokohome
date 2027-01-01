namespace Jellyfin.Plugin.Shokohome.HomeScreen;

/// <summary>
/// A homepage section. Providers are registered in the DI container; the registry, the layout
/// service, the API and the admin UI are all driven by this contract rather than hardcoded lists.
/// </summary>
public interface ISectionProvider
{
    /// <summary>Gets the stable section identifier used in configuration and URLs.</summary>
    string Id { get; }

    string DefaultTitle { get; }

    string Description { get; }

    /// <summary>Gets the default display mode ("landscape" or "poster").</summary>
    string DefaultDisplayMode { get; }

    int DefaultLimit { get; }

    bool EnabledByDefault { get; }

    /// <summary>Gets the section-specific option schema.</summary>
    IReadOnlyList<SectionOptionDefinition> Options { get; }

    /// <summary>
    /// Reports whether the section can currently produce data (e.g. Shoko configuration/reachability).
    /// </summary>
    Task<SectionAvailability> GetAvailabilityAsync(CancellationToken cancellationToken);

    Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken);
}
