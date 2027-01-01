using System.Globalization;
using MediaBrowser.Controller.Entities;

namespace Jellyfin.Plugin.Shokohome.Shoko;

/// <summary>
/// Lookup tables from Shoko series id / AniDB anime id to Jellyfin library items, built only
/// from stable provider IDs (never titles).
/// </summary>
public sealed class ShokoLibraryIndex
{
    public static readonly ShokoLibraryIndex Empty = new(new Dictionary<int, BaseItem>(), new Dictionary<int, BaseItem>());

    public ShokoLibraryIndex(IReadOnlyDictionary<int, BaseItem> byShokoSeriesId, IReadOnlyDictionary<int, BaseItem> byAniDbId)
    {
        ByShokoSeriesId = byShokoSeriesId;
        ByAniDbId = byAniDbId;
    }

    public IReadOnlyDictionary<int, BaseItem> ByShokoSeriesId { get; }

    public IReadOnlyDictionary<int, BaseItem> ByAniDbId { get; }

    public BaseItem? Find(int? shokoSeriesId, int? aniDbAnimeId)
    {
        if (shokoSeriesId is int shokoId && ByShokoSeriesId.TryGetValue(shokoId, out var byShoko))
        {
            return byShoko;
        }

        if (aniDbAnimeId is int aniDbId && ByAniDbId.TryGetValue(aniDbId, out var byAniDb))
        {
            return byAniDb;
        }

        return null;
    }

    public BaseItem? FindRelated(ShokoRelationIds ids)
    {
        return ids.Shoko is int shokoId && ByShokoSeriesId.TryGetValue(shokoId, out var byShoko)
            ? byShoko
            : ids.AniDB is int aniDbId && ByAniDbId.TryGetValue(aniDbId, out var byAniDb)
                ? byAniDb
                : null;
    }

    public static ShokoLibraryIndex Build(IEnumerable<BaseItem> items)
    {
        var byShoko = new Dictionary<int, BaseItem>();
        var byAniDb = new Dictionary<int, BaseItem>();

        foreach (var item in items)
        {
            if (TryGetProviderId(item, "Shoko Series", out var shokoId))
            {
                byShoko.TryAdd(shokoId, item);
            }

            if (TryGetProviderId(item, "AniDB", out var aniDbId))
            {
                byAniDb.TryAdd(aniDbId, item);
            }
        }

        return new ShokoLibraryIndex(byShoko, byAniDb);
    }

    public static bool TryGetProviderId(BaseItem item, string key, out int value)
    {
        value = 0;
        var providerIds = item.ProviderIds;
        if (providerIds is null)
        {
            return false;
        }

        foreach (var pair in providerIds)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(pair.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                && value > 0)
            {
                return true;
            }
        }

        return false;
    }
}
