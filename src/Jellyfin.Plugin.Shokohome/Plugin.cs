using Jellyfin.Plugin.Shokohome.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Shokohome;

/// <summary>
/// The shokohome plugin. Takes control of the Jellyfin homepage with a configurable,
/// anime-centric dashboard.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public static readonly Guid PluginId = Guid.Parse("4f7fb522-f82a-442e-a827-842e676244dc");

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;

        // Normalise persisted configuration once at startup. Migration never throws: invalid values
        // are replaced by defaults so a broken file cannot prevent the server from starting.
        var configuration = Configuration;
        var previousVersion = configuration.ConfigVersion;
        ConfigurationValidator.MigrateAndNormalize(configuration);
        if (previousVersion != configuration.ConfigVersion)
        {
            SaveConfiguration(configuration);
        }
    }

    public static Plugin? Instance { get; private set; }

    public override string Name => "Shokohome";

    public override Guid Id => PluginId;

    public override string Description => "An anime-centric homepage for Jellyfin with a server-wide layout, airing schedule, seasonal discovery and optional Shoko integration.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = "shokohome",
                DisplayName = "Shokohome",
                EmbeddedResourcePath = typeof(Plugin).Namespace + ".Configuration.config.html"
            }
        };
    }

    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is PluginConfiguration shokohomeConfiguration)
        {
            ConfigurationValidator.Normalize(shokohomeConfiguration);
        }

        base.UpdateConfiguration(configuration);
    }

    public static string GetCurrentPluginVersion()
    {
        return typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
    }
}
