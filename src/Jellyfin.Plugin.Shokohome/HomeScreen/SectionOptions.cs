using System.Globalization;
using Jellyfin.Plugin.Shokohome.Configuration;

namespace Jellyfin.Plugin.Shokohome.HomeScreen;

/// <summary>
/// Resolved option values for one section: provider defaults overlaid with persisted values.
/// Invalid configured values fall back to the provider's declared default.
/// </summary>
public sealed class SectionOptions
{
    private readonly Dictionary<string, string> _values;
    private readonly Dictionary<string, string> _defaults;

    public SectionOptions(IEnumerable<SectionOptionDefinition> definitions, IEnumerable<SectionOptionValue>? configured)
    {
        _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in definitions)
        {
            _defaults[definition.Key] = definition.DefaultValue;
            _values[definition.Key] = definition.DefaultValue;
        }

        if (configured is not null)
        {
            foreach (var option in configured)
            {
                if (!string.IsNullOrWhiteSpace(option.Key))
                {
                    _values[option.Key] = option.Value ?? string.Empty;
                }
            }
        }
    }

    public string GetString(string key, string fallback = "")
    {
        return _values.TryGetValue(key, out var value) && value.Length > 0 ? value : fallback;
    }

    public bool GetBool(string key, bool fallback = false)
    {
        if (_values.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed))
        {
            return parsed;
        }

        return _defaults.TryGetValue(key, out var defaultValue) && bool.TryParse(defaultValue, out var parsedDefault)
            ? parsedDefault
            : fallback;
    }

    public int GetInt(string key, int fallback = 0)
    {
        if (_values.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return _defaults.TryGetValue(key, out var defaultValue) && int.TryParse(defaultValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDefault)
            ? parsedDefault
            : fallback;
    }

    /// <summary>
    /// Returns the value only when it is one of the allowed values; otherwise the declared default
    /// (if allowed) or the fallback.
    /// </summary>
    public string GetChoice(string key, string fallback, params string[] allowed)
    {
        if (_values.TryGetValue(key, out var value) && Matches(value, allowed))
        {
            return Canonical(value, allowed);
        }

        if (_defaults.TryGetValue(key, out var defaultValue) && Matches(defaultValue, allowed))
        {
            return Canonical(defaultValue, allowed);
        }

        return fallback;
    }

    private static bool Matches(string? value, string[] allowed)
    {
        if (value is null)
        {
            return false;
        }

        foreach (var candidate in allowed)
        {
            if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string Canonical(string value, string[] allowed)
    {
        foreach (var candidate in allowed)
        {
            if (string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return value;
    }
}
