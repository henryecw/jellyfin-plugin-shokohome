namespace Jellyfin.Plugin.Shokohome.Configuration;

/// <summary>
/// Access to the current plugin configuration. Abstracted so services can be unit tested.
/// </summary>
public interface IPluginConfigurationProvider
{
    PluginConfiguration GetConfiguration();

    void Save(PluginConfiguration configuration);
}

public sealed class PluginConfigurationProvider : IPluginConfigurationProvider
{
    public PluginConfiguration GetConfiguration()
    {
        return Plugin.Instance?.Configuration ?? new PluginConfiguration();
    }

    public void Save(PluginConfiguration configuration)
    {
        var plugin = Plugin.Instance ?? throw new InvalidOperationException("The shokohome plugin is not initialized.");
        ConfigurationValidator.Normalize(configuration);
        plugin.UpdateConfiguration(configuration);
    }
}
