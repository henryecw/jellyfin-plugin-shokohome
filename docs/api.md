# API endpoints

All plugin endpoints live under `/Shokohome/...` and follow Jellyfin's conventions:

- JSON payloads use **PascalCase** property names (Jellyfin's API convention), except enum-like
  state values which are lowercase strings (`"ok"`, `"empty"`, `"unavailable"`, `"error"`).
- **Authentication:** `Authorization: MediaBrowser Client="…", Device="…", DeviceId="…",
  Version="…", Token="<access token>"` for API calls. For URLs loaded by `<img>` tags (the image
  proxy) the `ApiKey=<access token>` query parameter is accepted. Legacy `X-Emby-Token` and
  `api_key` are disabled by default on Jellyfin 12 and are **not** used.
- User endpoints require an authenticated Jellyfin user (`[Authorize]`). They never accept a
  user id parameter: the user is resolved from the `Jellyfin-UserId` claim.
- Admin endpoints require Jellyfin's elevated policy (`RequiresElevation`). Regular users get
  HTTP 403.
- Errors from Shoko-backed catalog endpoints return `503` with
  `{ "error": "shoko_unavailable", "message": "…" }`. Section results never fail because of
  Shoko; they report `state: "unavailable"`.

## User endpoints

### `GET /Shokohome/Home`

The homepage layout for the authenticated user: enabled sections in order, hero items, and
catalog status. Fast; no section data.

```json
{
  "HomepageEnabled": true,
  "HeroEnabled": true,
  "CurrentSeason": "Spring 2026",
  "ShokoConfigured": true,
  "ShokoAvailable": true,
  "Sections": [
    { "Id": "continue-watching", "Title": "Continue Watching", "DisplayMode": "landscape", "Limit": 12 },
    { "Id": "currently-airing", "Title": "Currently Airing", "DisplayMode": "landscape", "Limit": 16 }
  ],
  "Heroes": [
    {
      "ItemId": "…", "DetailsItemId": "…", "Title": "…", "Overview": "…",
      "ImageTag": "…", "BackdropTag": "…", "Subtitle": "Action", "ProductionYear": 2026,
      "CommunityRating": 8.1, "Tags": ["Action"],
      "PlayItemId": "…", "PlayAction": "resume", "PlayLabel": "Resume", "PlaybackPositionTicks": 1200000000
    }
  ]
}
```

`HomepageEnabled` is `false` when the administrator switched the homepage off (only that field
is present). `Heroes` may be empty (hero disabled, no candidates, or items without artwork).
`PlayAction` is `"resume"` or `"play"`; `DetailsItemId` opens the native details page.

### `GET /Shokohome/Home/Sections/{sectionId}`

Data for one enabled section of the authenticated user. `404` when the id is unknown or the
section is disabled (or the homepage is disabled).

```json
{
  "SectionId": "continue-watching",
  "Title": "Continue Watching",
  "Subtitle": null,
  "DisplayMode": "landscape",
  "State": "ok",
  "Message": null,
  "ViewMore": null,
  "Items": [ /* HomeCard */ ]
}
```

`State` is `ok`, `empty`, `unavailable` or `error`. `ViewMore` is one of `schedule`,
`seasons`, `seasons:{year}:{season}`. For `unavailable`/`error`, `Message` explains the state.

**HomeCard** (all fields optional unless noted):

| Field | Meaning |
|---|---|
| `Key` | Stable card key (`anidb:{id}` or the Jellyfin item id). |
| `ItemId` | Jellyfin item id (absent for external discovery cards). |
| `Title`, `Subtitle`, `EpisodeTitle`, `Note`, `Overview` | Text. `Subtitle` is the episode label for episodes or a year/season elsewhere. |
| `ImageTag`, `BackdropTag`, `BackdropItemId`, `SeriesItemId`, `SeriesImageTag`, `ImageUrl` | Artwork sources. The first three reference Jellyfin items by id (`Items/{id}/Images/...`); `ImageUrl` is a path relative to the Jellyfin root (`Shokohome/Images/shoko/{uid}`) for Shoko-proxied posters. |
| `Badge`, `InLibrary` | Corner badge (type/`Returning`/`TBA`); whether the card matches a library item. |
| `AirDate` | Reliable broadcast/streaming start (UTC). Only present when a countdown is allowed and the time is reliable. |
| `AirDateOnly` | Calendar date (`yyyy-MM-dd`) when no reliable time exists. |
| `IsDateOnly` | True for AniDB date-only entries. |
| `EpisodeNumber`, `TotalEpisodes` | Next/current episode number, total episode count for discovery entries. |
| `PlaybackPositionTicks`, `RunTimeTicks`, `PlayedPercentage` | User progress (library cards). |
| `MediaType`, `ItemType` | e.g. `Video`, `Episode`/`Movie`/`Series`/`TV`. |
| `IsPlayable`, `PlaybackAction` | `resume`/`play` when native playback can start from the card. |
| `DetailsUrl`, `CommunityRating`, `ProductionYear`, `Source`, `Tags`, `SeriesName` | Additional metadata (`Source` is `jellyfin` or `shoko`). |

### `GET /Shokohome/Home/Status`

`{ HomepageEnabled, ShokoConfigured, ShokoAvailable, CurrentSeason, EnabledSections, PluginVersion }`.

## Catalog endpoints (Shoko-backed)

All three return `503 { "error": "shoko_unavailable", … }` when Shoko is not configured or the
request fails, and require authentication.

### `GET /Shokohome/Catalog/Seasons`

`{ CurrentSeason, CalendarSeason, Seasons: [ { Year, Season, Count, IsCurrent, PosterUrl } ] }`.
Seasons are listed newest first as returned by Shoko (`Winter`/`Spring`/`Summer`/`Fall`;
`Autumn` is accepted as an alias in routes).

### `GET /Shokohome/Catalog/Seasons/{year}/{season}`

`{ Year, Season, IsCurrent, Items: [ SeasonAnime ] }` for a chart. Invalid year/season → `400`.
`SeasonAnime`: `AniDbId`, `Title`, `Type`, `Overview`, `Studios`, `Tags`, `EpisodeCount`,
`AiringStatus` (`Upcoming`/`Finished`/`Unknown`), `InLibrary`, `ItemId`, `ImageTag`, `PosterUrl`,
`NextEpisodeNumber`, `NextAirDate`, `NextAirDateOnly`, `IsDateOnly`. Restricted entries are
omitted.

### `GET /Shokohome/Catalog/Schedule?from={iso}&to={iso}`

Airing window. `from`/`to` must be ISO 8601 date-times **with an offset** (e.g.
`2026-04-10T00:00:00+02:00` or `…Z`), `to > from`, window ≤ 62 days; otherwise `400`.

```json
{
  "From": "2026-04-10T00:00:00+02:00",
  "To": "2026-04-17T00:00:00+02:00",
  "Items": [
    {
      "AiringId": "…", "SeriesTitle": "…", "AniDbAnimeId": 17000, "EpisodeNumber": 5, "EpisodeTitle": "…",
      "IsDateOnly": false, "AirDateOnly": null, "AiredAt": "2026-04-12T15:30:00+00:00", "EndsAt": "…",
      "IsDelayed": false, "IsEstimated": false, "Source": "Provider", "Channel": "Channel",
      "InLibrary": true, "ItemId": "…", "ImageTag": "…", "PosterUrl": null, "Overview": "…", "Tags": ["Action"]
    }
  ]
}
```

Entries are ordered by start; the browser groups them by local day. Date-only entries have
`AirDateOnly` and no `AiredAt`.

## Images

### `GET /Shokohome/Images/shoko/{imageId:guid}`

Authenticated (`[Authorize]`) proxy for Shoko artwork. Returns the image bytes with a private
cache header, or `404` when Shoko is not configured/unavailable or the image does not exist.
Only GUID ids are accepted; responses larger than 10 MB are rejected. Load with
`…?ApiKey=<token>` in an `<img>` tag.

## Admin endpoints (`RequiresElevation`)

### `GET /Shokohome/Admin/Config`

Returns `{ Config, Definitions, Libraries, Shoko, Cache }`:

- `Config` — the current configuration (see below). `Config.Shoko.ApiKey` is **never** present;
  `Config.Shoko.HasApiKey` reports whether a key is stored.
- `Definitions` — one entry per registered provider: `Id`, `DefaultTitle`, `Description`,
  `DefaultDisplayMode`, `DefaultLimit`, `EnabledByDefault`, `Available`, `UnavailableReason`,
  `Options: [ { Key, Label, Description, Type ("flag"|"number"|"text"|"select"), DefaultValue,
  Choices: [ { Value, Label } ], Min, Max } ]`. This schema drives the configuration page.
- `Libraries` — libraries visible to the calling admin: `{ Id, Name, CollectionType }`.
- `Shoko` — `{ Configured, Available, LastError, LastSuccessAt, LastFailureAt,
  ConsecutiveFailures }`.
- `Cache` — `{ Entries, Hits, StaleHits, Misses, Failures, Keys: [ { Key, ExpiresAt, IsStale } ] }`.

`Config` shape:

```json
{
  "HomepageEnabled": true, "HeroEnabled": true, "HeroRotate": false,
  "IncludedLibraries": ["…"],
  "Sections": [
    { "Id": "continue-watching", "Enabled": true, "Title": "", "Limit": 12, "DisplayMode": "landscape",
      "Options": [ { "Key": "hideCompleted", "Value": "true" }, { "Key": "includeMovies", "Value": "true" } ] }
  ],
  "Shoko": { "Enabled": true, "BaseUrl": "http://shoko:8111", "ApiKey": null, "ClearApiKey": false,
             "HasApiKey": true, "TimeoutSeconds": 10, "AiringHorizonDays": 14 },
  "Cache": { "SeasonalTtlMinutes": 360, "AiringTtlMinutes": 15, "RelationsTtlMinutes": 720,
             "StaleMinutes": 720, "BackgroundRefresh": true },
  "Anime": { "UseProviderIds": true, "UseGenreTags": true, "GenreTags": ["Anime"],
             "UsePathPatterns": false, "PathPatterns": [] }
}
```

### `PUT /Shokohome/Admin/Config`

Body: an `AdminConfigDto`. Semantics:

- Sections are kept in the submitted order; ids are matched against the registry. Unknown ids are
  dropped, duplicates keep the first.
- `Shoko.ApiKey`: a non-empty value replaces the stored key; `null`/empty keeps it;
  `ClearApiKey: true` removes it (and wins over `ApiKey`).
- Validation/normalisation: defs limits (1–50), timeout (1–120), horizon (1–60), TTL ranges,
  http(s)-only base URL, trimmed/deduplicated lists, display mode `landscape`/`poster` or empty.
- Side effects: Shoko caches and the library index are cleared and the connection backoff reset.
- Returns the saved configuration as an `AdminConfigDto` (without the key).

### `POST /Shokohome/Admin/Config/Reset`

Resets all settings to defaults; returns the default `AdminConfigDto`.

### `POST /Shokohome/Admin/Shoko/Test`

Body (camelCase or PascalCase accepted): `{ "baseUrl": "http://shoko:8111", "apiKey": "…" }`.
Omitted/empty values fall back to the stored settings. Returns `{ "Ok": true|false, "Message":
"…" }` with an actionable message. Updates the connection state.

### `GET /Shokohome/Admin/Cache`

Returns the cache status object described above.

### `POST /Shokohome/Admin/Cache/Refresh`

Clears Shoko caches and the library index, resets the Shoko backoff, returns the cache status.

## Web assets

### `GET /Shokohome/web/{file}`

Serves the two whitelisted embedded assets (`shokohome.js`, `shokohome.css`) with long cache
headers. Anonymous: they contain no secrets. Any other name is `404`.

## Web client injection

When homepage replacement is enabled, `GET /web`, `/web/` and `/web/index.html` include before
`</body>`:

```html
<meta name="shokohome-plugin" content="<version>">
<link rel="stylesheet" href="<base>/Shokohome/web/shokohome.css?v=<version>">
<script type="text/javascript" src="<base>/Shokohome/web/shokohome.js?v=<version>" defer></script>
```

`<base>` is Jellyfin's configured base URL. Injection is idempotent (marker check). When the
homepage is disabled, the document is served untouched.
