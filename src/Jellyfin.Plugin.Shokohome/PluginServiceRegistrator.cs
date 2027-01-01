using Jellyfin.Plugin.Shokohome.Anime;
using Jellyfin.Plugin.Shokohome.Caching;
using Jellyfin.Plugin.Shokohome.Configuration;
using Jellyfin.Plugin.Shokohome.HomeScreen;
using Jellyfin.Plugin.Shokohome.Sections;
using Jellyfin.Plugin.Shokohome.Services;
using Jellyfin.Plugin.Shokohome.Shoko;
using Jellyfin.Plugin.Shokohome.WebInjection;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Shokohome;

/// <summary>
/// Registers shokohome services with Jellyfin's DI container.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        ArgumentNullException.ThrowIfNull(serviceCollection);

        serviceCollection.AddSingleton(TimeProvider.System);
        serviceCollection.AddSingleton<IPluginConfigurationProvider, PluginConfigurationProvider>();
        serviceCollection.AddSingleton<AppCache>();
        serviceCollection.AddSingleton<ShokoConnectionState>();
        serviceCollection.AddSingleton<ShokoClient>();
        serviceCollection.AddSingleton<ShokoMetadataService>();
        serviceCollection.AddSingleton<JellyfinLibraryService>();
        serviceCollection.AddSingleton<ShokoLibraryIndexService>();
        serviceCollection.AddSingleton<CatalogService>();
        serviceCollection.AddSingleton<HomeService>();
        serviceCollection.AddSingleton<AdminService>();

        // Section providers are registered in default homepage order; IEnumerable<ISectionProvider>
        // preserves registration order for the registry.
        serviceCollection.AddSingleton<ISectionProvider, ContinueWatchingSection>();
        serviceCollection.AddSingleton<ISectionProvider, CurrentlyAiringSection>();
        serviceCollection.AddSingleton<ISectionProvider, NextEpisodesSection>();
        serviceCollection.AddSingleton<ISectionProvider, RecentlyAddedEpisodesSection>();
        serviceCollection.AddSingleton<ISectionProvider, ReturningSeriesSection>();
        serviceCollection.AddSingleton<ISectionProvider, RecentlyAddedAnimeSection>();
        serviceCollection.AddSingleton<ISectionProvider, NextUpSection>();
        serviceCollection.AddSingleton<ISectionProvider, LibraryDiscoverySection>();

        serviceCollection.AddSingleton<SectionRegistry>();
        serviceCollection.AddSingleton<HomeLayoutService>();

        serviceCollection.AddTransient<IStartupFilter, ShokohomeStartupFilter>();
    }
}
