# Shoko integration

Shoko is **optional and never mandatory**. This page explains what shokohome uses, how to set
it up, and exactly what degrades without it.

## Requirements

- **Shoko Server 6.x** with API v3 (Swagger is available at `http://<shoko>:8111/swagger/`).
- An API key created in Shoko under **Settings → API Keys**.
- Network access from the Jellyfin server to Shoko (server-to-server only; browsers never talk
  to Shoko).
- For **timed** airings: at least one Shoko airing-schedule provider plugin configured under
  Shoko **Settings → Airing Schedule**. Shoko Server ships no provider itself. Without one, only
  AniDB **date-only** entries exist: days, no times, no countdowns.

## Configuration

Dashboard → Plugins → Shokohome → **Shoko integration**:

1. **Use Shoko for airing and seasonal data** — on.
2. **Shoko server URL** — e.g. `http://shoko:8111` (no trailing slash needed; `http`/`https`
   only).
3. **API key** — paste the key. It is stored in the plugin configuration XML and is write-only
   through the API: the admin API only reports whether a key is stored, and no user endpoint ever
   includes it.
4. **Test connection** — reports either "Connected to Shoko Server. The airing schedule API is
   available." or an actionable error:
   - `Shoko Server rejected the API key (HTTP 401/403)…` — wrong/removed key or not admin for
     restricted routes.
   - `Shoko Server does not provide <route> (HTTP 404)…` — not Shoko 6 / API v3.
   - `Timed out contacting Shoko Server.` / `Unable to reach Shoko Server: …` — network, URL or
     container name problem.
5. **Save changes**.

## Endpoints used (verified against ShokoServer source)

| Purpose | Request |
|---|---|
| Season list | `GET /api/v3/AiringSchedule/Season?inCollection=true` |
| Season chart | `GET /api/v3/AiringSchedule/Season/{year}/{season}?inCollection=true&includeUnresolved=true&includeEstimates=true` |
| Airing window | `GET /api/v3/AiringSchedule/Airing?from=<utc>&to=<utc>&inCollection=true&includeUnresolved=true&includeEstimates=true&includeDateOnly=true` |
| Series relations | `GET /api/v3/Series/{shokoSeriesId}/Relations` |
| Images (proxy) | `GET /api/v3/Image/{imageUid}` |

Authentication is the `apikey` request header. `from`/`to` are always sent as UTC with an
explicit offset (Shoko rejects timestamps without an offset). The image proxy only accepts a
GUID and is authenticated as a Jellyfin user (`[Authorize]`); images are passed through with
size limits (10 MB) and a short private cache header.

## Matching Shoko data to Jellyfin items

Only **stable provider IDs** are used:

- Jellyfin item `ProviderIds["Shoko Series"]` → Shoko series id, and
- Jellyfin item `ProviderIds["AniDB"]` → AniDB anime id.

Both are written by [Shokofin](https://github.com/ShokoAnime/Shokofin) (and `AniDB` also by
other AniDB metadata plugins). Titles are never matched. Episodes resolve anime classification
through their series.

A per-library index of `Shoko Series` / `AniDB` provider ids is built from the user's visible
(and admin-selected) libraries and cached for the configured airing TTL.

## What each feature uses

| Feature | Data | Notes |
|---|---|---|
| Currently Airing | `AiringSchedule/Season/{year}/{season}` for the season flagged `IsCurrent` | In-library entries come first (matched items), external entries optional; next episode and airing info come from the entry's `NextAiring`. |
| Next Episodes | `AiringSchedule/Airing` window (today 00:00 UTC + configured horizon) | Only airings matched to library items; one card per series with its next airing. |
| Returning Series | Season charts for the current and next season + `Series/{id}/Relations` | See classification below. |
| Seasonal Anime view | `Season`, `Season/{year}/{season}` | Chart cards, synopsis, studios, tags, episode count, status, next airing, library availability. |
| Anime Schedule view | `Airing?from=&to=` | Day/week/upcoming views; the browser sends local-midnight windows with its UTC offset. |

### Returning Series classification (avoiding false positives)

A chart entry is classified as returning when either:

1. **Continuation** — its AniDB `StartSeason` is earlier than the season it is listed in; or
2. **Sequel with evidence** — a Shoko/AniDB relation of type `Prequel`, `MainStory` or
   `FullStory` points to a related series that exists in the library (`Shoko Series`/`AniDB` id).

New anime with no such relation are never shown. A related series found this way is displayed
as "Continues after …". The rules live in `Sections/ReturningRules.cs` and are unit tested.

## Date-only vs timed airings

Shoko returns `IsDateOnly = true` for AniDB air dates without a time. shokohome maps:

- reliable time (`AiredAt` or `OriginalAiredAt` on a non-date-only entry) → a UTC instant; the
  frontend shows the localized date/time and a live countdown;
- `IsDateOnly` / no time → a calendar date only (`AirDate`); the UI says "Date only" and never
  renders a countdown.

`IsDelayed` and `IsEstimated` are shown as badges in the schedule. The admin can disable
countdowns (they become date-only) or exclude date-only entries from Next Episodes.

## Caching and failure behaviour

- Shared Shoko data is cached in memory with a TTL per data kind (seasonal 6 h, airing 15 min,
  relations 12 h by default) plus a stale window (default 12 h). Stale entries are served
  immediately and refreshed in the background.
- Concurrent misses for the same data share one request.
- Failures are not cached. The connection state records the last error and applies exponential
  backoff (2–30 s) so a down Shoko is not hammered. Section requests during backoff return
  "unavailable" immediately.
- `POST /Shokohome/Admin/Cache/Refresh` clears Shoko caches and the backoff.
- With Shoko absent or down, airing sections return `state: "unavailable"` with a clear message;
  library sections are unaffected; the Seasonal Anime and Anime Schedule views explain that
  Shoko is needed. `GET /Shokohome/Catalog/*` returns HTTP 503 with `error: "shoko_unavailable"`.

## Verification status

The client is covered by unit tests for URL construction, encoding, authentication header,
response parsing (recorded Shoko v3 shapes), caching, error mapping and backoff. It has **not yet
been exercised against a live Shoko instance in the project's development environment**; do
that first when deploying and report any mismatch. No endpoints or response fields were
invented — they were read from the ShokoServer source (`AiringScheduleController.cs`,
`SeriesController.cs`, `ImageController.cs`, and the DTO classes under `API/v3/Models`).
