using Jellyfin.Plugin.Shokohome.Configuration;

namespace Jellyfin.Plugin.Shokohome.HomeScreen;

/// <summary>
/// One section with its effective settings after merging provider defaults with admin configuration.
/// </summary>
public sealed class EffectiveSection
{
    public required ISectionProvider Provider { get; init; }

    public required SectionConfig Config { get; init; }

    public required SectionOptions Options { get; init; }

    public required string Title { get; init; }

    public required int Limit { get; init; }

    public required string DisplayMode { get; init; }

    public required bool Enabled { get; init; }

    public SectionRequest CreateRequest(Jellyfin.Database.Implementations.Entities.User user)
    {
        return new SectionRequest
        {
            User = user,
            Config = Config,
            Options = Options,
            Title = Title,
            Limit = Limit,
            DisplayMode = DisplayMode
        };
    }
}

/// <summary>
/// Resolves the admin-controlled homepage layout. All layout authority lives here: what the
/// homepage shows is a pure function of the persisted configuration and the registered providers.
/// </summary>
public sealed class HomeLayoutService
{
    private readonly SectionRegistry _registry;

    public HomeLayoutService(SectionRegistry registry)
    {
        _registry = registry;
    }

    /// <summary>
    /// Returns every known section in render order (enabled and disabled).
    /// </summary>
    public IReadOnlyList<EffectiveSection> Resolve(PluginConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var result = new List<EffectiveSection>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var configured in config.Sections ?? new List<SectionConfig>())
        {
            if (configured is null)
            {
                continue;
            }

            var provider = _registry.Get(configured.Id?.Trim());
            if (provider is null || !seen.Add(provider.Id))
            {
                continue;
            }

            result.Add(Build(provider, configured));
        }

        // Providers added in a newer plugin version are appended with their defaults.
        foreach (var provider in _registry.Providers)
        {
            if (seen.Add(provider.Id))
            {
                result.Add(Build(provider, CreateDefaultConfig(provider)));
            }
        }

        return result;
    }

    public IReadOnlyList<EffectiveSection> ResolveEnabled(PluginConfiguration config)
    {
        return Resolve(config).Where(s => s.Enabled).ToList();
    }

    public EffectiveSection? Find(PluginConfiguration config, string? sectionId)
    {
        var id = ConfigurationValidator.NormalizeSectionId(sectionId);
        if (id.Length == 0)
        {
            return null;
        }

        return Resolve(config).FirstOrDefault(s => string.Equals(s.Provider.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public static SectionConfig CreateDefaultConfig(ISectionProvider provider)
    {
        return new SectionConfig
        {
            Id = provider.Id,
            Enabled = provider.EnabledByDefault,
            Title = string.Empty,
            Limit = 0,
            DisplayMode = string.Empty,
            Options = new List<SectionOptionValue>()
        };
    }

    /// <summary>
    /// Builds a fresh configuration containing all defaults from the registry.
    /// </summary>
    public PluginConfiguration CreateDefaultConfiguration()
    {
        return new PluginConfiguration
        {
            Sections = _registry.Providers.Select(CreateDefaultConfig).ToList()
        };
    }

    private static EffectiveSection Build(ISectionProvider provider, SectionConfig config)
    {
        var limit = config.Limit > 0
            ? Math.Clamp(config.Limit, ConfigurationValidator.MinLimit, ConfigurationValidator.MaxLimit)
            : provider.DefaultLimit;

        var configuredMode = (config.DisplayMode ?? string.Empty).Trim().ToLowerInvariant();
        var displayMode = configuredMode is DisplayModes.Landscape or DisplayModes.Poster
            ? configuredMode
            : NormalizeMode(provider.DefaultDisplayMode);

        var title = string.IsNullOrWhiteSpace(config.Title) ? provider.DefaultTitle : config.Title.Trim();

        return new EffectiveSection
        {
            Provider = provider,
            Config = config,
            Options = new SectionOptions(provider.Options, config.Options),
            Title = title,
            Limit = Math.Clamp(limit, ConfigurationValidator.MinLimit, ConfigurationValidator.MaxLimit),
            DisplayMode = displayMode,
            Enabled = config.Enabled
        };
    }

    private static string NormalizeMode(string? mode)
    {
        return string.Equals(mode, DisplayModes.Poster, StringComparison.OrdinalIgnoreCase) ? DisplayModes.Poster : DisplayModes.Landscape;
    }
}
