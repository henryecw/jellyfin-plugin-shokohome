using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Shokohome.Api.Dto;
using Jellyfin.Plugin.Shokohome.Caching;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Shoko;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Admin-facing operations: reading, validating and saving the homepage configuration, testing
/// the Shoko connection and inspecting caches. The Shoko API key is write-only here.
/// </summary>
public sealed class AdminService
{
    private readonly SectionRegistry _registry;
    private readonly HomeLayoutService _layout;
    private readonly IPluginConfigurationProvider _configProvider;
    private readonly JellyfinLibraryService _library;
    private readonly ShokoMetadataService _shoko;
    private readonly AppCache _cache;

    public AdminService(
        SectionRegistry registry,
        HomeLayoutService layout,
        IPluginConfigurationProvider configProvider,
        JellyfinLibraryService library,
        ShokoMetadataService shoko,
        AppCache cache)
    {
        _registry = registry;
        _layout = layout;
        _configProvider = configProvider;
        _library = library;
        _shoko = shoko;
        _cache = cache;
    }

    public async Task<AdminStateDto> GetStateAsync(User adminUser, CancellationToken cancellationToken)
    {
        var config = _configProvider.GetConfiguration();
        var definitions = new List<SectionDefinitionDto>();

        foreach (var section in _layout.Resolve(config))
        {
            var availability = await section.Provider.GetAvailabilityAsync(cancellationToken).ConfigureAwait(false);
            definitions.Add(new SectionDefinitionDto
            {
                Id = section.Provider.Id,
                DefaultTitle = section.Provider.DefaultTitle,
                Description = section.Provider.Description,
                DefaultDisplayMode = section.Provider.DefaultDisplayMode,
                DefaultLimit = section.Provider.DefaultLimit,
                EnabledByDefault = section.Provider.EnabledByDefault,
                Available = availability.Available,
                UnavailableReason = availability.Reason,
                Options = section.Provider.Options.Select(ToSchema).ToList()
            });
        }

        return new AdminStateDto
        {
            Config = ToDto(config),
            Definitions = definitions,
            Libraries = _library.GetUserLibraries(adminUser),
            Shoko = ToShokoStatus(config),
            Cache = GetCacheStatus()
        };
    }

    public async Task<AdminConfigDto> SaveAsync(AdminConfigDto dto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var existing = _configProvider.GetConfiguration();
        var config = AdminMapper.FromDto(dto, existing, _registry);
        _configProvider.Save(config);

        InvalidateAfterConfigChange();
        await Task.CompletedTask.ConfigureAwait(false);
        return ToDto(config);
    }

    public async Task<AdminConfigDto> ResetAsync()
    {
        var config = _layout.CreateDefaultConfiguration();
        _configProvider.Save(config);
        InvalidateAfterConfigChange();
        await Task.CompletedTask.ConfigureAwait(false);
        return ToDto(config);
    }

    public Task<ShokoTestResult> TestShokoAsync(ShokoTestRequest? request, CancellationToken cancellationToken)
    {
        return _shoko.TestConnectionAsync(request?.BaseUrl, request?.ApiKey, cancellationToken);
    }

    public CacheStatusDto GetCacheStatus()
    {
        var snapshot = _cache.GetSnapshot();
        return new CacheStatusDto
        {
            Entries = snapshot.Entries,
            Hits = snapshot.Hits,
            StaleHits = snapshot.StaleHits,
            Misses = snapshot.Misses,
            Failures = snapshot.Failures,
            Keys = snapshot.Keys.Select(k => new CacheEntryDto { Key = k.Key, ExpiresAt = k.ExpiresAt, IsStale = k.IsStale }).ToList()
        };
    }

    public CacheStatusDto RefreshCaches()
    {
        _shoko.InvalidateCaches();
        _cache.RemoveByPrefix("library:");
        _shoko.ResetConnection();
        return GetCacheStatus();
    }

    public AdminConfigDto ToDto(PluginConfiguration config)
    {
        return AdminMapper.ToDto(config, _layout);
    }

    public ShokoStatusDto ToShokoStatus(PluginConfiguration? config = null)
    {
        var snapshot = _shoko.GetStatus();
        return new ShokoStatusDto
        {
            Configured = _shoko.IsConfigured(config ?? _configProvider.GetConfiguration()),
            Available = snapshot.IsAvailable,
            LastError = snapshot.LastError,
            LastSuccessAt = snapshot.LastSuccessAt,
            LastFailureAt = snapshot.LastFailureAt,
            ConsecutiveFailures = snapshot.ConsecutiveFailures
        };
    }

    private void InvalidateAfterConfigChange()
    {
        _shoko.InvalidateCaches();
        _shoko.ResetConnection();
        _cache.RemoveByPrefix("library:");
    }

    private static SectionOptionSchemaDto ToSchema(SectionOptionDefinition option)
    {
        return new SectionOptionSchemaDto
        {
            Key = option.Key,
            Label = option.Label,
            Description = option.Description,
            Type = option.Type.ToString().ToLowerInvariant(),
            DefaultValue = option.DefaultValue,
            Choices = option.Choices.Select(c => new SectionOptionChoiceDto { Value = c.Value, Label = c.Label }).ToList(),
            Min = option.Min,
            Max = option.Max
        };
    }
}
