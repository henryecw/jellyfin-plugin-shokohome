using Jellyfin.Plugin.Shokohome.HomeScreen;

namespace Jellyfin.Plugin.Shokohome.Sections;

public abstract class SectionProviderBase : ISectionProvider
{
    public abstract string Id { get; }

    public abstract string DefaultTitle { get; }

    public abstract string Description { get; }

    public abstract string DefaultDisplayMode { get; }

    public abstract int DefaultLimit { get; }

    public virtual bool EnabledByDefault => true;

    public virtual IReadOnlyList<SectionOptionDefinition> Options => Array.Empty<SectionOptionDefinition>();

    public virtual Task<SectionAvailability> GetAvailabilityAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(SectionAvailability.Ok);
    }

    public abstract Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken cancellationToken);

    protected SectionResult Ok(SectionRequest request, IReadOnlyList<HomeCard> items, string? subtitle = null, string? viewMore = null)
    {
        return SectionResult.Ok(Id, request.Title, request.DisplayMode, items, subtitle, viewMore);
    }

    protected SectionResult Unavailable(SectionRequest request, string message, string? viewMore = null)
    {
        return SectionResult.Unavailable(Id, request.Title, request.DisplayMode, message, viewMore);
    }
}
