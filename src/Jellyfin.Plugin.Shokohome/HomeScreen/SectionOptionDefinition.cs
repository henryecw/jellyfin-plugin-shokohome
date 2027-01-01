namespace Jellyfin.Plugin.Shokohome.HomeScreen;

public enum SectionOptionType
{
    Flag,
    Number,
    Text,
    Select
}

public sealed record SectionOptionChoice(string Value, string Label);

/// <summary>
/// Describes one section-specific option. The admin UI renders controls from these definitions.
/// </summary>
public sealed class SectionOptionDefinition
{
    public required string Key { get; init; }

    public required string Label { get; init; }

    public string Description { get; init; } = string.Empty;

    public SectionOptionType Type { get; init; } = SectionOptionType.Flag;

    public string DefaultValue { get; init; } = "false";

    public IReadOnlyList<SectionOptionChoice> Choices { get; init; } = Array.Empty<SectionOptionChoice>();

    public int? Min { get; init; }

    public int? Max { get; init; }
}

public static class SectionOption
{
    public static SectionOptionDefinition Bool(string key, string label, bool defaultValue, string description = "") => new()
    {
        Key = key,
        Label = label,
        Type = SectionOptionType.Flag,
        DefaultValue = defaultValue ? "true" : "false",
        Description = description
    };

    public static SectionOptionDefinition Number(string key, string label, int defaultValue, int min, int max, string description = "") => new()
    {
        Key = key,
        Label = label,
        Type = SectionOptionType.Number,
        DefaultValue = defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Min = min,
        Max = max,
        Description = description
    };

    public static SectionOptionDefinition Text(string key, string label, string defaultValue = "", string description = "") => new()
    {
        Key = key,
        Label = label,
        Type = SectionOptionType.Text,
        DefaultValue = defaultValue,
        Description = description
    };

    public static SectionOptionDefinition Select(string key, string label, string defaultValue, IReadOnlyList<SectionOptionChoice> choices, string description = "") => new()
    {
        Key = key,
        Label = label,
        Type = SectionOptionType.Select,
        DefaultValue = defaultValue,
        Choices = choices,
        Description = description
    };
}
