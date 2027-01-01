using Jellyfin.Plugin.Shokohome.Caching;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.Shoko;
using MediaBrowser.Controller.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Builds and caches the provider-ID lookup between Jellyfin library items and Shoko/AniDB ids.
/// The index depends only on library content (shared data); it contains no user state.
/// </summary>
public sealed class ShokoLibraryIndexService
{
    private readonly JellyfinLibraryService _library;
    private readonly AppCache _cache;
    private readonly IPluginConfigurationProvider _config;
    private readonly ILogger<ShokoLibraryIndexService> _logger;

    public ShokoLibraryIndexService(
        JellyfinLibraryService library,
        AppCache cache,
        IPluginConfigurationProvider config,
        ILogger<ShokoLibraryIndexService> logger)
    {
        _library = library;
        _cache = cache;
        _config = config;
        _logger = logger;
    }

    public async Task<ShokoLibraryIndex> GetIndexAsync(Jellyfin.Database.Implementations.Entities.User user, CancellationToken cancellationToken)
    {
        var scope = _library.GetScopedLibraryIds(user);
        var key = "library:shoko-index:" + string.Join("-", scope.OrderBy(g => g).Select(g => g.ToString("N")));
        var ttlMinutes = Math.Clamp(_config.GetConfiguration().Cache?.AiringTtlMinutes ?? 15, 1, 1440);

        try
        {
            var index = await _cache.GetOrCreateAsync(
                key,
                _ =>
                {
                    var items = _library.GetAllShowsAndMovies(user);
                    return Task.FromResult<ShokoLibraryIndex?>(ShokoLibraryIndex.Build(items));
                },
                TimeSpan.FromMinutes(ttlMinutes),
                TimeSpan.Zero,
                cancellationToken).ConfigureAwait(false);

            return index ?? ShokoLibraryIndex.Empty;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to build the Shoko library index.");
            return ShokoLibraryIndex.Empty;
        }
    }
}
