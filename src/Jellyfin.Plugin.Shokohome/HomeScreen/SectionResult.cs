using Jellyfin.Plugin.Shokohome.Configuration;

namespace Jellyfin.Plugin.Shokohome.HomeScreen;

public static class SectionStates
{
    public const string Ok = "ok";
    public const string Empty = "empty";
    public const string Unavailable = "unavailable";
    public const string Error = "error";
}

public static class DisplayModes
{
    public const string Landscape = "landscape";
    public const string Poster = "poster";
}

public sealed class SectionAvailability
{
    public SectionAvailability(bool available, string? reason = null)
    {
        Available = available;
        Reason = reason;
    }

    public bool Available { get; }

    public string? Reason { get; }

    public static SectionAvailability Ok { get; } = new(true);

    public static SectionAvailability Unavailable(string reason) => new(false, reason);
}

/// <summary>
/// Result of one section for one user. Sections are independent: each carries its own state.
/// </summary>
public sealed class SectionResult
{
    public string SectionId { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string? Subtitle { get; init; }

    public string DisplayMode { get; init; } = DisplayModes.Landscape;

    public string State { get; init; } = SectionStates.Ok;

    public string? Message { get; init; }

    public IReadOnlyList<HomeCard> Items { get; init; } = Array.Empty<HomeCard>();

    /// <summary>Gets an optional in-app view link (e.g. "schedule", "seasons") or a Jellyfin URL.</summary>
    public string? ViewMore { get; init; }

    public static SectionResult Ok(string id, string title, string displayMode, IReadOnlyList<HomeCard> items, string? subtitle = null, string? viewMore = null)
    {
        return new SectionResult
        {
            SectionId = id,
            Title = title,
            Subtitle = subtitle,
            DisplayMode = displayMode,
            State = items.Count > 0 ? SectionStates.Ok : SectionStates.Empty,
            Items = items,
            ViewMore = viewMore
        };
    }

    public static SectionResult Unavailable(string id, string title, string displayMode, string message, string? viewMore = null)
    {
        return new SectionResult
        {
            SectionId = id,
            Title = title,
            DisplayMode = displayMode,
            State = SectionStates.Unavailable,
            Message = message,
            ViewMore = viewMore
        };
    }

    public static SectionResult Error(string id, string title, string displayMode, string message)
    {
        return new SectionResult
        {
            SectionId = id,
            Title = title,
            DisplayMode = displayMode,
            State = SectionStates.Error,
            Message = message
        };
    }
}

/// <summary>
/// Everything a provider needs to answer for the authenticated user.
/// </summary>
public sealed class SectionRequest
{
    public required Jellyfin.Database.Implementations.Entities.User User { get; init; }

    public required SectionConfig Config { get; init; }

    public required SectionOptions Options { get; init; }

    public required string Title { get; init; }

    public required int Limit { get; init; }

    public required string DisplayMode { get; init; }
}
