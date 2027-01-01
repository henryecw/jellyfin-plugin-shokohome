using System.Reflection;
using System.Text;

namespace Jellyfin.Plugin.Shokohome.Services;

/// <summary>
/// Reads the frontend assets embedded in the plugin assembly. Only the fixed set of known
/// resource names is served.
/// </summary>
public static class EmbeddedAssets
{
    public const string ScriptResource = "Jellyfin.Plugin.Shokohome.Frontend.shokohome.js";
    public const string StyleResource = "Jellyfin.Plugin.Shokohome.Frontend.shokohome.css";
    public const string ConfigPageResource = "Jellyfin.Plugin.Shokohome.Configuration.config.html";

    private static readonly Assembly PluginAssembly = typeof(EmbeddedAssets).Assembly;
    private static readonly Lazy<byte[]> Script = new(() => ReadBytes(ScriptResource), LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly Lazy<byte[]> Style = new(() => ReadBytes(StyleResource), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Returns the bytes and content type of a known web asset served under /Shokohome/web/.
    /// Returns null for unknown names so only the whitelisted files can be fetched.
    /// </summary>
    public static (byte[] Bytes, string ContentType)? GetWebAsset(string? file)
    {
        return file switch
        {
            "shokohome.js" => (Script.Value, "text/javascript; charset=utf-8"),
            "shokohome.css" => (Style.Value, "text/css; charset=utf-8"),
            _ => null
        };
    }

    public static string ReadText(string resourceName)
    {
        using var stream = PluginAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' was not found.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static byte[] ReadBytes(string resourceName)
    {
        using var stream = PluginAssembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' was not found.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
